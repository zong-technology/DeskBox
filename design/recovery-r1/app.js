"use strict";

const params = new URLSearchParams(location.search);
const variant = params.get("variant") === "b" ? "b" : "a";
const requestedRoute = params.get("view");
const [view, title] = routes.find(([key]) => key === requestedRoute) || routes[0];
const themeOptions = ["system","light","dark"];
let theme = themeOptions.includes(params.get("theme")) ? params.get("theme") : variant === "a" ? "light" : "dark";
const root = document.documentElement;
const system = matchMedia("(prefers-color-scheme: dark)");
const viewContent = screens[view](variant);
const layoutLabel = variant === "a" ? "A / 单工作区" : "B / 多栏工作区";
let toastTimeout;
let selectedFile = 2;
let searchType = "正文";
let focusBeforeDrawer = null;
root.dataset.variant = variant;

function routeLink(route, mode = variant, color = theme) {
  const p = new URLSearchParams({variant:mode,view:route});
  if (color) p.set("theme",color);
  return "index.html?" + p;
}

function paneMarkup(descriptor) {
  if (!descriptor) return "";
  const {title:label,side,content} = descriptor;
  const initiallyHidden = variant === "a" || innerWidth <= 1170;
  return `<aside class="pane ${side}" data-pane="${side}" aria-label="${label}" ${initiallyHidden ? "hidden" : ""}>
    <div class="pane-title"><h2>${label}</h2>
      ${button("收起","toggle-" + side,'aria-label="收起' + label + '"')}</div>
    <div class="pane-content">${content}</div></aside>`;
}
function resizeRail(side, descriptor) {
  if (variant === "a" || !descriptor) return "";
  const width = side === "left" ? 235 : 294;
  return `<div class="sizer" data-sizer="${side}" role="separator" tabindex="0" aria-orientation="vertical"
    aria-label="调整${descriptor.title}宽度" aria-valuemin="160" aria-valuemax="450" aria-valuenow="${width}" ${innerWidth <= 1170 ? "hidden" : ""}></div>`;
}
function navigation() {
  let group = "";
  return routes.map(([key,name,icon,category]) => {
    const divider = category === group ? "" : `<li><label>${category}</label></li>`;
    group = category;
    return divider + `<li><a href="${routeLink(key)}" ${view === key ? 'aria-current="page" class="current"' : ""}>
      <span class="nav-icon" aria-hidden="true">${icon}</span><span>${name}</span></a></li>`;
  }).join("");
}

document.querySelector("#app").innerHTML = `
  <header class="top">
    <a class="brand" href="${routeLink("home")}"><span class="brand-mark" aria-hidden="true"></span><span>DeskBox</span></a>
    <a class="button project-switch" href="${routeLink("projects")}" aria-label="当前项目 CIP-L02，打开项目中心">
      <span><strong>${project.name}</strong><small class="mono">${project.id} / ${project.revision}</small></span>
      <span aria-hidden="true">⌄</span>
    </a>
    ${button('<span aria-hidden="true">⌕</span> 搜索工程资料 <kbd>Ctrl+K</kbd>',"global-search",'class="command"')}
    <div class="layout-controls">
      <a class="button ghost" href="review.html">评审首页</a>
      <nav class="mode-switch" aria-label="布局方案">
        <a href="${routeLink(view,"a",null)}" aria-current="${variant === "a"}">单工作区 A</a>
        <a href="${routeLink(view,"b",null)}" aria-current="${variant === "b"}">多栏 B</a>
      </nav>
      <select aria-label="预览主题" data-theme-select><option value="light">浅色</option><option value="dark">深色</option><option value="system">跟随系统</option></select>
    </div>
  </header>
  <nav class="nav" aria-label="一级页面"><ul>${navigation()}</ul></nav>
  <main id="workspace" class="workspace" tabindex="-1">
    <div class="page-head"><div><p class="eyebrow">${viewContent.kicker}</p><h1>${title}</h1>
      <p class="subtitle">${viewContent.subtitle}</p></div>${viewContent.actions}</div>
    <div class="page-body split">
      ${paneMarkup(viewContent.left)}${resizeRail("left",viewContent.left)}
      <div class="main-flow ${view === "ai" ? "chat-main" : ""}">${viewContent.main}</div>
      ${resizeRail("right",viewContent.right)}${paneMarkup(viewContent.right)}
      <button class="drawer-screen" type="button" data-action="close-drawers" tabindex="-1" aria-label="收起辅助面板" hidden></button>
    </div>
  </main>
  <footer class="statusbar"><span class="mono">${project.id} · ${project.revision}</span><span class="provenance-short">工程样本 · 仅本地</span>
    <span>${layoutLabel}</span><span>设计预览 · 合成资料 · 业务动作未连接</span></footer>
  <dialog aria-labelledby="search-heading">
    <div class="dialog-head"><h2 id="search-heading">工程资料与页面</h2>${button("关闭","close-search")}</div>
    <div class="dialog-body"><input aria-label="搜索预览页面" placeholder="输入页面名称、PT-204 或工作流" type="search">
      <div data-global-results>${routes.map(([key,name]) => `<a href="${routeLink(key)}">${name}</a>`).join("")}</div></div>
  </dialog>
  <div class="toast" role="status" hidden></div>
`;
document.title = "DeskBox · " + title + " · " + layoutLabel;

const dialog = document.querySelector("dialog");
const globalInput = dialog.querySelector("input");
const scrim = document.querySelector(".drawer-screen");

function notify(text) {
  const status = document.querySelector(".toast");
  status.textContent = text;
  status.hidden = false;
  clearTimeout(toastTimeout);
  toastTimeout = setTimeout(() => { status.hidden = true; },4100);
}
function applyTheme() {
  root.dataset.theme = theme === "system" ? (system.matches ? "dark" : "light") : theme;
  document.querySelectorAll("[data-theme-select]").forEach(el => { el.value = theme; });
  document.querySelectorAll("[data-theme-href]").forEach(el => { el.href = routeLink(el.dataset.themeHref); });
}
function setTheme(value) {
  theme = value;
  const updated = new URL(location);
  updated.searchParams.set("theme",theme);
  history.replaceState({}, "", updated);
  applyTheme();
  const navLinks = document.querySelectorAll(".nav a, .brand, .project-switch, .page-head a, .main-flow a, .pane a, [data-global-results] a");
  navLinks.forEach(anchor => {
    const url = new URL(anchor.href);
    if (url.pathname === location.pathname) {
      url.searchParams.set("theme",theme);
      anchor.href = url;
    }
  });
}
function overlayed() { return variant === "a" || innerWidth <= 1170; }
function setPane(side, open) {
  const el = document.querySelector('[data-pane="' + side + '"]');
  if (!el) return;
  if (open && overlayed()) {
    const opposite = side === "left" ? "right" : "left";
    setPane(opposite,false);
  }
  el.hidden = !open;
  document.querySelectorAll('.page-head [data-action="toggle-' + side + '"]').forEach(toggle => {
    toggle.setAttribute("aria-expanded", String(open));
  });
  const rail = document.querySelector('[data-sizer="' + side + '"]');
  if (rail) rail.hidden = !open || overlayed();
  scrim.hidden = !overlayed() || !document.querySelector("[data-pane]:not([hidden])");
}
function togglePane(side, trigger, force = false) {
  const el = document.querySelector('[data-pane="' + side + '"]');
  if (!el) return;
  const open = force || el.hidden;
  if (open && el.hidden) focusBeforeDrawer = trigger;
  setPane(side,open);
  if (open && overlayed()) el.querySelector(".pane-title button").focus();
  else if (!open && focusBeforeDrawer) focusBeforeDrawer.focus();
}
function closeDrawers() {
  setPane("left",false);
  setPane("right",false);
  if (focusBeforeDrawer && focusBeforeDrawer.isConnected) focusBeforeDrawer.focus();
}
function markButtons(el, cluster, aria = "aria-pressed") {
  document.querySelectorAll(cluster).forEach(button => {
    if (button === el) button.setAttribute(aria,"true");
    else button.removeAttribute(aria);
  });
}

function desktopBack() {
  const tiles = document.querySelector("[data-files-tiles]");
  const table = document.querySelector("[data-files-table]");
  const locationLabel = document.querySelector("[data-desktop-location]");
  const gridMode = document.querySelector('[data-action="desktop-grid"][aria-pressed=true]');
  document.querySelector("[data-folder-sample]").hidden = true;
  locationLabel.textContent = "工作区 › CIP-L02 › 项目目录";
  tiles.hidden = !gridMode;
  table.hidden = !!gridMode;
}
function fileDetails(index) {
  const [kind,name,desc,time,size] = files[index];
  const box = document.querySelector("[data-file-detail]");
  box.innerHTML = `<h3 class="break">${name}</h3><p class="muted">${desc}</p>` +
    details([["类型",kind],["大小",size || "—"],["修改",time],["所属项目",project.id]]) +
    '<p class="caption mono break">' + project.local + "\\" + name + "</p>" +
    (index === 2 ? excerpt : "");
}
function searchFixture() {
  const search = document.querySelector('[data-form="knowledge-search"] input');
  const query = search.value.trim().toLowerCase();
  let count = 0;
  for (const [index, node] of Array.from(document.querySelectorAll("[data-kind]")).entries()) {
    const [name,where,note,kind] = hits[index];
    const source = searchType === "正文" ? [name,where,note].join(" ") : name;
    node.hidden = kind !== searchType && searchType === "正文" || !source.toLowerCase().includes(query);
    if (!node.hidden) count++;
  }
  document.querySelector("[data-hit-count]").textContent = count + " 条" + searchType + "命中";
  document.querySelector("[data-search-empty]").hidden = count > 0;
}
function showTia(action) {
  document.querySelectorAll("[data-tia-panel]").forEach(panel => { panel.hidden = panel.dataset.tiaPanel !== action; });
  document.querySelectorAll(".tabs [data-action^=tia-]").forEach(tab => {
    if (tab.dataset.action === action) tab.setAttribute("aria-current","true");
    else tab.removeAttribute("aria-current");
  });
}
function openSearch() {
  if (!dialog.open) dialog.showModal();
  globalInput.focus();
}
function showGlobalResults() {
  const query = globalInput.value.trim().toLowerCase();
  const matched = routes.filter(([key,name]) => (key + name).toLowerCase().includes(query));
  if (query.includes("pt-204") || query.includes("工程") || query.includes("plc")) {
    for (const key of ["tia","search"]) {
      if (!matched.some(([found]) => found === key)) matched.push(routes.find(([found]) => found === key));
    }
  }
  document.querySelector("[data-global-results]").innerHTML = matched.length ?
    matched.map(([key,name]) => `<a href="${routeLink(key)}">${name}</a>`).join("") :
    '<p class="muted">当前设计样本没有匹配；可从左侧导航打开其他页面。</p>';
}

applyTheme();
system.addEventListener("change",applyTheme);
if (view === "desktop") fileDetails(selectedFile);
for (const side of ["left","right"]) {
  const pane = document.querySelector('[data-pane="' + side + '"]');
  if (pane) setPane(side,!pane.hidden);
}
if (view === "ai" && params.get("state") === "new") {
  document.querySelector(".chat-main").classList.add("conversation-empty");
}
globalInput.addEventListener("input",showGlobalResults);

document.addEventListener("change",event => {
  if (event.target.matches("[data-theme-select]")) setTheme(event.target.value);
});
document.addEventListener("keydown",event => {
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
    event.preventDefault();
    openSearch();
  } else if (event.key === "Escape" && !scrim.hidden) {
    closeDrawers();
  } else if (event.target.id === "compose" && event.key === "Enter" && !event.shiftKey) {
    event.preventDefault();
    event.target.form.requestSubmit();
  }
});
document.addEventListener("submit",event => {
  const form = event.target;
  if (!form.dataset.form) return;
  event.preventDefault();
  const query = form.querySelector('[name="q"]');
  switch(form.dataset.form) {
    case "knowledge-search": searchFixture(); break;
    case "desktop-filter":
      if (query.value.trim()) desktopBack();
      document.querySelectorAll("[data-file]").forEach(el => {
        const active = el.textContent.toLowerCase().includes(query.value.trim().toLowerCase());
        if (el.closest("tr")) el.closest("tr").hidden = !active;
        else el.hidden = !active;
      });
      break;
    case "tia-object":
      showTia(query.value.toLowerCase().includes("pt-204") ? "tia-tags" : "tia-code");
      break;
    case "chat":
      notify("设计预览保留问题输入。模型与工具没有执行。");
      break;
    default:
      notify("该控件展示计划中的入口。");
  }
});
document.addEventListener("click",event => {
  const target = event.target.closest("[data-action]");
  if (!target) return;
  const action = target.dataset.action;
  if (action.startsWith("toggle-")) { togglePane(action.slice(7),target,target.classList.contains("link")); return; }
  if (action.startsWith("tia-")) { showTia(action); return; }
  switch(action) {
    case "global-search": openSearch(); break;
    case "close-search": dialog.close(); break;
    case "close-drawers": closeDrawers(); break;
    case "reset-design": location.href = routeLink(view,variant,null); break;
    case "desktop-source":
      selectedFile = Number(target.dataset.file);
      fileDetails(selectedFile);
      markButtons(target,".files-grid [data-file]","aria-current");
      if (target.closest("tr")) {
        document.querySelectorAll("tbody tr[data-selected]").forEach(row => row.removeAttribute("data-selected"));
        target.closest("tr").setAttribute("data-selected","");
      }
      if (files[selectedFile][0] === "目录") {
        document.querySelector("[data-files-table]").hidden = true;
        document.querySelector("[data-files-tiles]").hidden = true;
        document.querySelector("[data-folder-sample]").hidden = false;
        document.querySelector("[data-desktop-location]").textContent = "工作区 › CIP-L02 › " + files[selectedFile][1];
      } else togglePane("right",target,true);
      break;
    case "desktop-table":
    case "desktop-grid":
    case "desktop-compact":
      markButtons(target,'[data-action="desktop-table"],[data-action="desktop-grid"],[data-action="desktop-compact"]');
      document.querySelector("[data-files-table]").classList.toggle("dense-files",action === "desktop-compact");
      desktopBack();
      break;
    case "desktop-back": desktopBack(); break;
    case "desktop-mode-a":
    case "desktop-mode-b":
      markButtons(target,'[data-action="desktop-mode-a"],[data-action="desktop-mode-b"]');
      desktopBack();
      if (action === "desktop-mode-b") document.querySelector("[data-desktop-location]").textContent = "Windows › 桌面 · 设计样本";
      break;
    case "software":
      notify(target.dataset.app + " · 设计预览的直接启动位置。");
      break;
    case "ai-mode":
      markButtons(target,'[data-action="ai-mode"]');
      document.querySelector('label[for="compose"]').textContent = target.dataset.mode;
      document.querySelector("#compose").focus();
      break;
    case "new-chat":
      document.querySelector(".chat-main").classList.add("conversation-empty");
      document.querySelector("#compose").value = "";
      document.querySelector("#compose").focus();
      break;
    case "knowledge-name":
    case "knowledge-text":
      searchType = action === "knowledge-name" ? "文件名" : "正文";
      markButtons(target,'[data-action^="knowledge-"]');
      searchFixture();
      break;
    case "workflow-preview":
      document.querySelector("[data-workflow-result]").hidden = false;
      document.querySelector("[data-workflow-result]").scrollIntoView({block:"nearest"});
      break;
    default:
      notify("该控件展示计划中的入口。");
  }
});

document.querySelectorAll("[data-sizer]").forEach(rail => {
  const side = rail.dataset.sizer;
  const pane = document.querySelector('[data-pane="' + side + '"]');
  let drag = null;
  function resize(requestedWidth) {
    const body = rail.parentElement;
    const other = body.querySelector(side === "left" ? ".pane.right" : ".pane.left");
    const max = Math.max(160,Math.min(450,body.clientWidth - (other ? other.offsetWidth : 0) - 455));
    const width = Math.min(max,Math.max(160,Math.round(requestedWidth)));
    pane.style.width = width + "px";
    pane.style.flexBasis = width + "px";
    rail.setAttribute("aria-valuenow",String(width));
    rail.setAttribute("aria-valuemax",String(max));
  }
  rail.setAttribute("aria-valuenow",String(pane.offsetWidth || Number(rail.getAttribute("aria-valuenow"))));
  rail.addEventListener("pointerdown",event => {
    drag = {x:event.clientX,width:pane.offsetWidth};
    rail.setPointerCapture(event.pointerId);
  });
  rail.addEventListener("pointermove",event => {
    if (drag) resize(drag.width + (event.clientX - drag.x) * (side === "left" ? 1 : -1));
  });
  rail.addEventListener("lostpointercapture",() => { drag = null; });
  rail.addEventListener("keydown",event => {
    if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
    event.preventDefault();
    const delta = (event.key === "ArrowLeft" ? -16 : 16) * (side === "left" ? 1 : -1);
    resize(pane.offsetWidth + delta);
  });
});
