// Version switcher of the documentation site, served from the site root and loaded by every page
// of every version (site-deploy.yml adds the script tag when it assembles the versions).
// It reads versions.json next to it, adds a version menu to the navigation bar, and on an older
// version's page a banner that links to the latest version. Switching keeps the reader on the
// same page when the other version has it, and goes to that version's home page otherwise.
(() => {
  "use strict";

  const script = document.currentScript;
  if (!script) return;
  const siteRoot = new URL(".", script.src);

  const ready = new Promise((resolve) => {
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", resolve, { once: true });
    else resolve();
  });

  Promise.all([fetch(new URL("versions.json", siteRoot)).then((r) => (r.ok ? r.json() : [])), ready])
    .then(([versions]) => init(versions))
    .catch(() => {});

  function init(versions) {
    if (!Array.isArray(versions) || versions.length === 0) return;
    const latest = versions.find((v) => v.latest) || versions[0];
    const path = location.pathname.endsWith("/") ? location.pathname : location.pathname + "/";
    const current = versions.find((v) => !v.latest && path.startsWith(v.path)) || latest;
    // The page's path within its version, e.g. "guides/math" (no trailing slash, like Lunet's links).
    const page = location.pathname.slice(current.path.length).replace(/^\/+|\/+$/g, "");

    const targetOf = (version) => version.path + page + location.hash;

    addMenu(versions, current, targetOf);
    if (current !== latest) addBanner(current, latest, targetOf);
  }

  function addMenu(versions, current, targetOf) {
    const bar = document.querySelector(".navbar-right");
    if (!bar) return;

    const menu = element("div", { class: "dropdown" });
    const button = element("button", {
      class: "btn btn-outline-secondary btn-sm dropdown-toggle",
      type: "button",
      "data-bs-toggle": "dropdown",
      "aria-expanded": "false",
      "aria-label": `Documentation version: ${current.version}`,
    });
    button.append(element("i", { class: "bi bi-tag me-1", "aria-hidden": "true" }), current.version);

    const list = element("ul", { class: "dropdown-menu dropdown-menu-end" });
    for (const version of versions) {
      const link = element("a", { class: "dropdown-item", href: targetOf(version) });
      link.textContent = version.latest ? `${version.version} (latest)` : version.version;
      if (version === current) {
        link.classList.add("active");
        link.setAttribute("aria-current", "page");
      } else {
        link.addEventListener("click", (e) => go(e, version, targetOf));
      }
      const item = element("li", {});
      item.append(link);
      list.append(item);
    }

    menu.append(button, list);
    bar.prepend(menu);
  }

  function addBanner(current, latest, targetOf) {
    const section = document.querySelector("#lunet > .lunet > section") || document.querySelector("main") || document.body;
    const banner = element("div", { class: "alert alert-warning", role: "note" });
    const link = element("a", { href: targetOf(latest), class: "alert-link" });
    link.textContent = `the latest version (${latest.version})`;
    link.addEventListener("click", (e) => go(e, latest, targetOf));
    banner.append(`You are reading the documentation of MarkView.Avalonia ${current.version}. See this page in `, link, ".");
    section.prepend(banner);
  }

  // Goes to the same page in another version, or to that version's home page when it has no such page.
  function go(event, version, targetOf) {
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    const target = targetOf(version);
    fetch(target.split("#")[0], { method: "HEAD" })
      .then((r) => (r.ok ? target : version.path))
      .catch(() => version.path)
      .then((url) => location.assign(url));
  }

  function element(name, attributes) {
    const node = document.createElement(name);
    for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, value);
    return node;
  }
})();
