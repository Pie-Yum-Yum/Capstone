/* =========================================================
   layout.js :: the header, nav, left sidebar and footer that
   every page shares. Edit them HERE once, not on each page.
   ========================================================= */

var SITE_NAME = "Pies Bakery";            // <- the big title in the banner
var TAGLINE   = "✧ welcome to my lil corner of the web ✧";

var TICKER = "♡ hi hi, welcome in! ♡ new: my capstone game The Mystic Scribe Mage has its own page now ♡ " +
             "grab a snack and stay a while ♡ best viewed with the lights off and a cup of tea ♡";

// top nav bar: [link, label]  (links are relative to the site root)
var NAV = [
  ["index.html",               "home"],
  ["index.html#about",         "about me"],
  ["index.html#projects",      "projects"],
  ["mystic-scribe-mage/",      "the mystic scribe mage"]
];

// sub-nav shown at the top of the game pages
var GAME_NAV = [
  ["mystic-scribe-mage/index.html",   "overview"],
  ["mystic-scribe-mage/users-perspective.html",      "user's perspective"],
  ["mystic-scribe-mage/developers-perspective.html", "developer's perspective"],
  ["mystic-scribe-mage/my-perspective.html",         "my perspective"],
  ["mystic-scribe-mage/bibliography.html",           "bibliography"],
  // ["mystic-scribe-mage/devlog.html",  "devlog"], -- devlog can be re-added if wanted
  ["mystic-scribe-mage/spells.html",  "spellbook"],
  ["mystic-scribe-mage/gallery.html", "screenshots"]
];

function win(title, body) {
  return '<div class="win"><div class="win-title">' + title +
         '<span class="ctrl"><i>-</i><i>&#9633;</i><i>x</i></span></div>' +
         '<div class="win-body">' + body + '</div></div>';
}

// left sidebar (on every page). {root} becomes the path back to the site root.
var SIDEBAR =
  win("Navigation", `
    <div class="menu">
      <div class="grp">me</div>
      <a href="{root}index.html">home</a>
      <a href="{root}index.html#about">about me</a>
      <a href="{root}index.html#likes">things i like</a>
      <div class="grp">projects</div>
      <a href="{root}mystic-scribe-mage/">the mystic scribe mage</a>
      <a href="{root}mystic-scribe-mage/users-perspective.html">&nbsp;&nbsp;&rsaquo; user's perspective</a>
      <a href="{root}mystic-scribe-mage/developers-perspective.html">&nbsp;&nbsp;&rsaquo; developer's perspective</a>
      <a href="{root}mystic-scribe-mage/my-perspective.html">&nbsp;&nbsp;&rsaquo; my perspective</a>
      <a href="{root}mystic-scribe-mage/bibliography.html">&nbsp;&nbsp;&rsaquo; bibliography</a>
      <a href="{root}mystic-scribe-mage/devlog.html">&nbsp;&nbsp;&rsaquo; devlog</a>
      <a href="{root}mystic-scribe-mage/spells.html">&nbsp;&nbsp;&rsaquo; spellbook</a>
      <div class="grp">other</div>
      <a href="{root}index.html#updates">updates</a>
    </div>`) +
  win("Status", `
    <span class="label">mood:</span> <span class="fill">disheveled</span><br>
    <span class="label">playing:</span> <span class="fill">with my cat</span><br>
    <span class="label">listening:</span> <span class="fill">to the rain</span><br>
    <span class="label">working on:</span> <span class="fill">my capstone!</span>
    `) +
  win("Stamps", `
    <div class="blinkie">&hearts; I Love PIE &hearts;</div>
    <div class="blinkie alt">&#10023; MADE W/ LOVE &#10023;</div>
    <div class="buttons" style="margin-top:6px">
      <span class="b88 a">Unity is <br>EVIL</span>
      <span class="b88 b">neocities</span>
      <span class="b88 d">Cats &gt; Dogs</span>
      <span class="b88 e">pastel<br>forever</span>
      <span class="b88 f">best viewed<br>at night</span>
      <span class="b88 g"><a href="https://grrrl.valentinely.cc/" target="_blank"><img src="{root}madebya.png" alt="made by a girl"></a></span>
    </div>`);

var FOOTER = `&copy; 2026 Pie Enterprise &middot; made with &hearts; and too many energy drinks &middot;
  hosted on <a href="https://neocities.org">neocities</a>`;

/* ---------- builds the page (no need to edit below) ---------- */
(function () {
  var root = document.body.getAttribute("data-root") || "";

  function norm(p) { return p.replace(/index\.html$/, "").replace(/\.html$/, ""); }
  var here = norm(location.pathname);
  function link(item, cls) {
    var href = root + item[0];
    var a = document.createElement("a"); a.href = href;
    var isHere = !a.hash && norm(a.pathname) === here;
    return '<a href="' + href + '"' + (isHere ? ' class="here"' : "") + ">" + item[1] + "</a>";
  }
  function fill(id, html) { var el = document.getElementById(id); if (el) el.innerHTML = html; }

  fill("header", '<h1 class="title">' + SITE_NAME + '</h1><p class="tagline">' + TAGLINE + "</p>");
  fill("nav", NAV.map(function (n) { return link(n); }).join(' <span class="sep">&hearts;</span> '));
  fill("ticker", "<span>" + TICKER + "</span>");
  fill("side", SIDEBAR.replace(/\{root\}/g, root));
  fill("footer", FOOTER);

  var gn = document.getElementById("gamenav");
  if (gn) {
    gn.innerHTML = GAME_NAV.map(function (n) { return link(n); }).join("");
    gn.parentNode.classList.add("panel");
  }

  // little calendar (index page)
  var cal = document.getElementById("calendar");
  if (cal) {
    var now = new Date(), y = now.getFullYear(), m = now.getMonth();
    var first = new Date(y, m, 1).getDay(), days = new Date(y, m + 1, 0).getDate();
    var prevDays = new Date(y, m, 0).getDate();
    var h = '<table class="cal"><caption>' +
      now.toLocaleString("en", { month: "long" }).toLowerCase() + " " + y +
      "</caption><tr><th>s</th><th>m</th><th>t</th><th>w</th><th>t</th><th>f</th><th>s</th></tr><tr>";
    for (var i = 0; i < 42; i++) {
      var d = i - first + 1, cls = "", txt = d;
      if (d < 1) { cls = "other"; txt = prevDays + d; }
      else if (d > days) { cls = "other"; txt = d - days; }
      else if (d === now.getDate()) cls = "today";
      h += '<td class="' + cls + '">' + txt + "</td>";
      if (i % 7 === 6) { if (d >= days) break; h += "</tr><tr>"; }
    }
    cal.innerHTML = h + "</tr></table>";
  }

  // per-visitor visit counter (lives in that visitor's own browser only)
  var c = document.getElementById("visits");
  if (c) {
    var n = 1;
    try { n = (parseInt(localStorage.getItem("site-visits"), 10) || 0) + 1; localStorage.setItem("site-visits", n); } catch (e) {}
    c.textContent = ("000000" + n).slice(-6);
  }
})();
