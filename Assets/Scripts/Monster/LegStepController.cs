using UnityEngine;
using System.Collections;

/// <summary>
/// Controls one leg's full lifecycle: deciding when to step (based on drift
/// between current and desired foot position), picking crawl vs grapple,
/// and managing two separate visual rigs -
///   - spiderRigRoot: the jointed leg hierarchy (drives LegIKChain)
///   - tentacleRigRoot: the single-piece tentacle (drives TentacleStretch)
///
/// Only one rig is "emerged" (visible, scaled up) at a time. If a step uses
/// the same style as the last one, the leg stays emerged and just moves -
/// it only retracts into the body and swaps rigs when the NEXT step needs
/// the other style.
/// </summary>
public class LegStepController : MonoBehaviour
{
    public enum StepStyle { Grapple, Crawl }

    [Header("References")]
    public Transform footTarget;          // shared target both rigs' scripts read from
    public Transform legAnchor;           // fixed point on the body this leg searches outward from
    public Transform bodyCenter;          // the monster's core/center - outward direction is computed FROM this
    public LayerMask surfaceMask;

    [Header("Rigs")]
    [Tooltip("Parent object wrapping the jointed spider-leg hierarchy. Scaled 0->1 to emerge/retract.")]
    public Transform spiderRigRoot;
    [Tooltip("Parent object wrapping the single-piece tentacle mesh. Scaled 0->1 to emerge/retract.")]
    public Transform tentacleRigRoot;
    [Tooltip("Which style this leg starts already emerged as. Make sure the matching rig root starts " +
             "at scale 1 and active in the scene, and the other starts at scale 0 and inactive.")]
    public StepStyle startingStyle = StepStyle.Crawl;

    [Header("Emerge / retract")]
    public float emergeDuration = 0.25f;
    public float retractDuration = 0.2f;

    [Header("Step trigger")]
    public float stepThreshold = 0.6f;
    public float searchRadius = 1.5f;
    public int searchRays = 12;
    [Tooltip("Max angle (degrees) a candidate foothold ray is allowed to stray from the computed outward direction. " +
             "Keeps footholds from crossing to the other side of the body - lower = tighter/safer, " +
             "higher = more natural spread but more risk of reaching under/across the body.")]
    public float searchConeAngle = 50f;
    [Tooltip("On: the leg aims straight out to its side of Body Center (left or right), wherever along the body " +
             "the anchor sits. Off: aims along the line from Body Center's pivot to the anchor (old behaviour - " +
             "legs mounted toward the front or back end up aiming forwards or backwards).")]
    public bool sidewaysFromSpine = true;
    [Tooltip("Swings this leg's aim toward the front (positive) or back (negative), in degrees. Use it to fan " +
             "front legs forward and back legs backward like a spider. Only with Sideways From Spine.")]
    [Range(-80f, 80f)]
    public float splayAngle = 0f;
    [Tooltip("How much to tilt the outward direction downward, so legs prefer footholds toward the ground " +
             "rather than searching straight out at body height. 0 = pure outward, 1 = mostly downward.")]
    [Range(0f, 1f)]
    public float groundBias = 0.4f;
    [Tooltip("Only used when the leg's straight-out ray hits nothing: how often to re-run the random foothold search.")]
    public float desiredRecalcInterval = 0.05f;

    [Header("Anti double-step")]
    [Tooltip("Lands the foot this many seconds ahead of where the body is heading, so it isn't already " +
             "behind (and due another step) the moment it lands. 0 = land exactly under the anchor.")]
    public float stepLeadTime = 0.2f;
    [Tooltip("While moving, how far ahead of the anchor the aim point sits, as a fraction of Step Threshold. " +
             "0.5 = the foot lands half a stride ahead and steps once it's half a stride behind, so it stays " +
             "centred under the body instead of always trailing.")]
    [Range(0f, 0.9f)]
    public float strideCentering = 0.5f;
    [Tooltip("Speed (m/s) at which the full Stride Centering lead applies. Slower than this leads less, so a " +
             "stopping monster doesn't keep reaching forward.")]
    public float fullLeadSpeed = 1f;
    [Tooltip("A foot must stay planted at least this long before it may step again.")]
    public float minPlantTime = 0.15f;
    [Tooltip("Each step picks a random angle (up to this many degrees) off the straight-out direction and " +
             "keeps it until the next step. Gives variety without the target jittering between frames.")]
    [Range(0f, 45f)]
    public float footholdVariation = 12f;

    [Header("Grapple (tentacle) style")]
    public float grappleSpeed = 14f;
    public float grappleHoldTime = 0.6f;

    [Header("Crawl (spider) style")]
    public float crawlSpeed = 4f;
    public float crawlArcHeight = 0.25f;
    public float crawlHoldTime = 0.9f;

    [Header("Randomization")]
    [Range(0f, 1f)]
    public float grappleChance = 0.5f;

    bool isStepping = false;
    StepStyle currentStyle;
    Vector3 currentFootPosition;
    Vector3 desiredFootPosition;
    float recalcTimer = 0f;

    // Stable foothold tracking (see FindDesiredFoothold).
    Vector3 fallbackFoothold;
    bool straightRayMissed;
    float variationTilt;
    float variationSpin;
    Vector3 bodyVelocity;
    Vector3 lastBodyPosition;

    public bool IsStepping => isStepping;

    Transform Body => bodyCenter != null ? bodyCenter : legAnchor;

    void Start()
    {
        currentStyle = startingStyle;
        currentFootPosition = footTarget.position;
        lastBodyPosition = Body.position;
        fallbackFoothold = Body.InverseTransformPoint(TryFindFoothold(out Vector3 found) ? found : footTarget.position);
        desiredFootPosition = FindDesiredFoothold(Vector3.zero);

        // Make sure the scene matches what this script thinks is emerged.
        // (You still need to set the correct starting scale/active state on
        // the rig objects yourself - this just keeps them in sync going forward.)
        SetRigState(spiderRigRoot, currentStyle == StepStyle.Crawl ? 1f : 0f);
        SetRigState(tentacleRigRoot, currentStyle == StepStyle.Grapple ? 1f : 0f);
    }

    void Update()
    {
        UpdateBodyVelocity();

        // The random search is only a fallback for when the straight ray misses (edges, odd geometry).
        recalcTimer -= Time.deltaTime;
        if (straightRayMissed && recalcTimer <= 0f)
        {
            // Stored relative to the body, so between searches it moves with the monster instead of being
            // left behind in the world.
            if (TryFindFoothold(out Vector3 found)) fallbackFoothold = Body.InverseTransformPoint(found);
            recalcTimer = desiredRecalcInterval;
        }

        // Drift is measured against the LEADING aim point, not the spot beside the anchor. Measuring against the
        // anchor meant the foot only stepped once it was a full threshold behind, so it spent most of its time
        // trailing and the legs looked dragged.
        desiredFootPosition = FindDesiredFoothold(Lead());

        if (isStepping) return;

        float drift = Vector3.Distance(currentFootPosition, desiredFootPosition);
        if (drift > stepThreshold)
        {
            StartCoroutine(DoLegCycle());
        }
    }

    void UpdateBodyVelocity()
    {
        float dt = Time.deltaTime;
        Vector3 position = Body.position;
        if (dt > 0f)
        {
            Vector3 raw = (position - lastBodyPosition) / dt;
            // Smoothed so one jerky frame doesn't fling the foot. A teleport (checkpoint load) is ignored.
            if (raw.magnitude < 50f) bodyVelocity = Vector3.Lerp(bodyVelocity, raw, 1f - Mathf.Exp(-10f * dt));
        }
        lastBodyPosition = position;
    }

    // How far ahead of the anchor (in the direction the body is moving) the aim point sits: half a stride to keep
    // the foot centred, plus how far the body travels during the swing. Capped below stepThreshold so that when
    // the monster stops and the aim point pulls back to the anchor, it doesn't trigger a step backwards.
    Vector3 Lead()
    {
        float speed = bodyVelocity.magnitude;
        if (speed < 0.01f) return Vector3.zero;

        float moving = Mathf.Clamp01(speed / Mathf.Max(fullLeadSpeed, 0.01f));
        float reach = stepThreshold * strideCentering * moving + speed * stepLeadTime;
        reach = Mathf.Min(reach, stepThreshold * 0.9f, searchRadius * 0.5f);
        return bodyVelocity / speed * reach;
    }

    // The foothold the leg wants right now. Deterministic: one ray straight out from the anchor (plus this
    // step's fixed variation), so it slides smoothly with the body instead of jumping around between frames.
    // "lead" shifts the ray origin to predict where the body is going.
    Vector3 FindDesiredFoothold(Vector3 lead)
    {
        Vector3 dir = DirectionInCone(GetOutwardDirection(), variationTilt, variationSpin);
        if (Physics.Raycast(legAnchor.position + lead, dir, out RaycastHit hit, searchRadius, surfaceMask))
        {
            straightRayMissed = false;
            return hit.point;
        }

        straightRayMissed = true;
        return Body.TransformPoint(fallbackFoothold) + lead;
    }

    void RollStepVariation()
    {
        variationTilt = Random.Range(0f, footholdVariation);
        variationSpin = Random.Range(0f, 360f);
    }

    Transform GetRig(StepStyle style) => style == StepStyle.Crawl ? spiderRigRoot : tentacleRigRoot;

    void SetRigState(Transform rig, float scale)
    {
        if (rig == null) return;
        rig.gameObject.SetActive(scale > 0f);
        rig.localScale = Vector3.one * scale;
    }

    IEnumerator DoLegCycle()
    {
        isStepping = true;
        RollStepVariation();

        Transform activeRig = GetRig(currentStyle);

        // If the current rig isn't already emerged (e.g. right after a
        // previous style swap), emerge it first before moving.
        if (activeRig != null && activeRig.localScale.x < 0.99f)
        {
            yield return StartCoroutine(ScaleRig(activeRig, 0f, 1f, emergeDuration));
        }

        // Perform the actual foot movement.
        if (currentStyle == StepStyle.Grapple)
            yield return StartCoroutine(DoGrappleStep());
        else
            yield return StartCoroutine(DoCrawlStep());

        // Decide the NEXT step's style now, so we know whether to retract.
        StepStyle nextStyle = (Random.value < grappleChance) ? StepStyle.Grapple : StepStyle.Crawl;

        if (nextStyle != currentStyle)
        {
            // Retract current rig, swap which rig is active.
            yield return StartCoroutine(ScaleRig(activeRig, 1f, 0f, retractDuration));
            currentStyle = nextStyle;

            Transform newRig = GetRig(currentStyle);

            // The leg is hidden now, so move the foot to where it should be. Otherwise it sat still for the
            // whole retract + emerge while the body walked away from it - the main source of trailing legs.
            MoveFootToAimPoint();

            // Emerge the new rig immediately, then take a catch-up step to a
            // FRESHLY computed target rather than leaving the foot stationary
            // until the next Update() drift check fires - the retract+emerge
            // time alone lets the body drift further away, so waiting an
            // extra cycle on top of that is what was causing the lag.
            if (newRig != null)
            {
                yield return StartCoroutine(ScaleRig(newRig, 0f, 1f, emergeDuration, followAimPoint: true));

                // Only catch up if the body really moved during the swap - otherwise this was a tiny,
                // pointless second step right after the first.
                float drift = Vector3.Distance(currentFootPosition, desiredFootPosition);
                if (drift > stepThreshold * 0.5f)
                {
                    if (currentStyle == StepStyle.Grapple)
                        yield return StartCoroutine(DoGrappleStep());
                    else
                        yield return StartCoroutine(DoCrawlStep());
                }
            }
        }
        // else: leave the current rig emerged, nothing to swap.

        isStepping = false;
    }

    void MoveFootToAimPoint()
    {
        Vector3 aim = FindDesiredFoothold(Lead());
        footTarget.position = aim;
        currentFootPosition = aim;
    }

    // followAimPoint: keep the foot on the aim point while the rig grows out of the body, so it emerges where
    // the leg should be rather than where the body was a moment ago.
    IEnumerator ScaleRig(Transform rig, float from, float to, float duration, bool followAimPoint = false)
    {
        if (rig == null) yield break;

        if (to > 0f) rig.gameObject.SetActive(true);

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(duration, 0.0001f);
            float eased = Mathf.SmoothStep(from, to, Mathf.Clamp01(t));
            rig.localScale = Vector3.one * eased;
            if (followAimPoint) MoveFootToAimPoint();
            yield return null;
        }

        rig.localScale = Vector3.one * to;
        if (to <= 0f) rig.gameObject.SetActive(false);
    }

    // Random search for a foothold in the leg's cone. False if every ray missed.
    bool TryFindFoothold(out Vector3 foothold)
    {
        Vector3 origin = legAnchor.position;
        Vector3 best = currentFootPosition;
        float bestScore = float.MinValue;
        bool foundAny = false;

        for (int i = 0; i < searchRays; i++)
        {
            Vector3 outwardWorld = GetOutwardDirection();
            Vector3 dir = RandomDirectionInCone(outwardWorld, searchConeAngle);

            if (Physics.Raycast(origin, dir, out RaycastHit hit, searchRadius, surfaceMask))
            {
                float idealDist = searchRadius * 0.6f;
                float score = -Mathf.Abs(hit.distance - idealDist);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = hit.point;
                    foundAny = true;
                }
            }
        }

        foothold = best;
        return foundAny;
    }

    // Computes the true outward direction for this leg based on body geometry
    // (anchor position relative to body center) rather than the anchor's own
    // rotation - robust even if anchors were only positioned, never individually
    // rotated to face outward.
    Vector3 GetOutwardDirection()
    {
        if (bodyCenter == null)
        {
            // Fallback if bodyCenter wasn't assigned - not as reliable, but
            // better than nothing.
            return legAnchor.forward;
        }

        Vector3 outward;
        if (sidewaysFromSpine)
        {
            // Straight out to this leg's side of the body, ignoring how far forward/back the anchor sits.
            // Using (anchor - centre) directly made any leg mounted ahead of or behind bodyCenter's pivot
            // aim forwards or backwards instead of out to the side.
            float side = Vector3.Dot(legAnchor.position - bodyCenter.position, bodyCenter.right) >= 0f ? 1f : -1f;
            outward = bodyCenter.right * side;
            // Splay: positive angles swing the foot toward the front on either side.
            outward = Quaternion.AngleAxis(-splayAngle * side, bodyCenter.up) * outward;
        }
        else
        {
            outward = (legAnchor.position - bodyCenter.position).normalized;
        }

        Vector3 blended = Vector3.Lerp(outward, Vector3.down, groundBias).normalized;
        return blended;
    }

    // Returns a random direction within maxAngleDegrees of "forward" - used to
    // keep foothold search rays from ever pointing back across the body.
    Vector3 RandomDirectionInCone(Vector3 forward, float maxAngleDegrees)
    {
        forward.Normalize();

        // Build an arbitrary perpendicular basis around "forward".
        Vector3 perpendicular = Vector3.Cross(forward, Vector3.up);
        if (perpendicular.sqrMagnitude < 0.0001f)
            perpendicular = Vector3.Cross(forward, Vector3.right);
        perpendicular.Normalize();

        float tiltAngle = Random.Range(0f, maxAngleDegrees);
        float spinAngle = Random.Range(0f, 360f);

        Quaternion tilt = Quaternion.AngleAxis(tiltAngle, perpendicular);
        Quaternion spin = Quaternion.AngleAxis(spinAngle, forward);

        return spin * tilt * forward;
    }

    // Same as RandomDirectionInCone, but with the angles supplied, so a direction can stay fixed for a whole step.
    Vector3 DirectionInCone(Vector3 forward, float tiltAngle, float spinAngle)
    {
        forward.Normalize();
        if (tiltAngle <= 0f) return forward;

        Vector3 perpendicular = Vector3.Cross(forward, Vector3.up);
        if (perpendicular.sqrMagnitude < 0.0001f)
            perpendicular = Vector3.Cross(forward, Vector3.right);
        perpendicular.Normalize();

        Quaternion tilt = Quaternion.AngleAxis(tiltAngle, perpendicular);
        Quaternion spin = Quaternion.AngleAxis(spinAngle, forward);
        return spin * tilt * forward;
    }

    // Both steps chase a LIVE target (re-aimed every frame, ahead of the body) instead of the spot picked
    // when the step started. The body keeps moving during the swing, so a fixed spot was already behind -
    // and due another step - the moment the foot landed.
    IEnumerator DoGrappleStep()
    {
        Vector3 start = footTarget.position;
        Vector3 destination = FindDesiredFoothold(Lead());
        float t = 0f;

        while (t < 1f)
        {
            t += Time.deltaTime * grappleSpeed;
            destination = FindDesiredFoothold(Lead());
            footTarget.position = Vector3.Lerp(start, destination, EaseOutBack(Mathf.Clamp01(t)));
            yield return null;
        }

        footTarget.position = destination;
        currentFootPosition = destination;
        yield return StartCoroutine(HoldUntilDriftOrTimeout(grappleHoldTime));
    }

    IEnumerator DoCrawlStep()
    {
        Vector3 start = footTarget.position;
        Vector3 destination = FindDesiredFoothold(Lead());
        float t = 0f;

        while (t < 1f)
        {
            t += Time.deltaTime * crawlSpeed;
            float clamped = Mathf.Clamp01(t);
            destination = FindDesiredFoothold(Lead());
            Vector3 flatPos = Vector3.Lerp(start, destination, clamped);
            float lift = Mathf.Sin(clamped * Mathf.PI) * crawlArcHeight;
            footTarget.position = flatPos + Vector3.up * lift;
            yield return null;
        }

        footTarget.position = destination;
        currentFootPosition = destination;
        yield return StartCoroutine(HoldUntilDriftOrTimeout(crawlHoldTime));
    }

    // Waits up to holdTime, but bails out early once drift between the
    // foot's current and desired position builds back past stepThreshold -
    // otherwise a leg sits through its FULL hold time even while the body
    // keeps moving away underneath it, and steadily falls behind.
    // It always stays planted for at least minPlantTime first.
    IEnumerator HoldUntilDriftOrTimeout(float holdTime)
    {
        float elapsed = 0f;
        while (elapsed < holdTime)
        {
            elapsed += Time.deltaTime;

            float drift = Vector3.Distance(currentFootPosition, desiredFootPosition);
            if (elapsed >= minPlantTime && drift > stepThreshold)
                yield break; // don't wait out the rest of the hold - step again now

            yield return null;
        }
    }

    float EaseOutBack(float x)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(desiredFootPosition, 0.06f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(currentFootPosition, 0.06f);
    }
}