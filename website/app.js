(() => {
  "use strict";
  const fallback = "https://github.com/weixing29/DeskNotes/releases/latest";
  const apiRoot = "/desknotes-api/api";
  const official = ["www.roxilingt.com", "roxilingt.com"].includes(location.hostname);
  const siteOrigin = official ? location.origin : "https://www.roxilingt.com";
  const versionNodes = document.querySelectorAll("[data-version]");
  const status = document.getElementById("release-status");
  const direct = document.getElementById("direct-download");
  const zip = document.getElementById("zip-download");
  const directLabel = document.getElementById("direct-label");
  const checksumWrap = document.getElementById("checksum-wrap");
  const checksum = document.getElementById("checksum");
  const copy = document.getElementById("copy-sha");
  function isPublicVersion(v) {
    if (typeof v !== "string" || !/^\d{1,4}\.\d{1,4}\.\d{1,4}$/.test(v)) return false;
    const a = v.split(".").map(Number);
    return a[0] > 1 || (a[0] === 1 && (a[1] > 4 || (a[1] === 4 && a[2] >= 2)));
  }
  function fail() {
    status.textContent = "请查看 GitHub 发布页";
    direct.href = zip.href = fallback;
    directLabel.textContent = "查看 Windows 发布版";
  }
  async function getRelease() {
    try {
      const response = await fetch(siteOrigin + apiRoot + "/version/latest", {cache:"no-store", credentials:"omit"});
      if (!response.ok) throw new Error("version unavailable");
      const info = await response.json();
      if (!isPublicVersion(info.version) || typeof info.sha256 !== "string" || !/^[0-9a-f]{64}$/i.test(info.sha256)) throw new Error("invalid manifest");
      const version = info.version;
      const filePath = apiRoot + "/update/DeskNotes-" + version + ".zip";
      const manifestURL = new URL(info.url);
      if (manifestURL.protocol !== "https:" || !["www.roxilingt.com","roxilingt.com"].includes(manifestURL.hostname) || manifestURL.pathname !== filePath || manifestURL.search || manifestURL.hash || manifestURL.username || manifestURL.password) throw new Error("untrusted download");
      const zipUrl = siteOrigin + filePath;
      let zipCheck;
      try { zipCheck = await fetch(zipUrl, {method:"HEAD", credentials:"omit", cache:"no-store"}); } catch (_) {}
      if (!zipCheck || !zipCheck.ok || !zipCheck.headers.get("content-type")?.toLowerCase().includes("application/")) throw new Error("package unavailable");
      versionNodes.forEach((node) => { node.textContent = "v" + version; });
      zip.href = zipUrl;
      checksum.textContent = info.sha256.toLowerCase();
      checksumWrap.hidden = false;
      direct.href = zipUrl;
      directLabel.textContent = "下载 Windows ZIP";
      status.textContent = "官方 ZIP · SHA-256";
      const exeUrl = siteOrigin + apiRoot + "/update/DeskNotes-Setup-" + version + ".exe";
      try {
        const exeCheck = await fetch(exeUrl, {method:"HEAD", credentials:"omit", cache:"no-store"});
        if (exeCheck.ok && exeCheck.headers.get("content-type")?.toLowerCase().includes("application/")) {
          direct.href = exeUrl;
          directLabel.textContent = "下载 Windows 安装器";
          status.textContent = "安装器 / ZIP 已发布";
        }
      } catch (_) { /* ZIP stays the verified fallback. */ }
    } catch (_) { fail(); }
  }
  copy.addEventListener("click", async () => {
    if (!checksum.textContent) return;
    try {
      await navigator.clipboard.writeText(checksum.textContent);
      copy.textContent = "已复制";
      setTimeout(() => { copy.textContent = "复制"; }, 1800);
    } catch (_) {
      const selection = window.getSelection();
      const range = document.createRange();
      range.selectNodeContents(checksum);
      selection.removeAllRanges(); selection.addRange(range);
      copy.textContent = "已选中";
    }
  });
  async function getCloudInfo() {
    const statusNode = document.getElementById("cloud-status");
    try {
      const response = await fetch(siteOrigin + apiRoot + "/public/info", {cache:"no-store", credentials:"omit"});
      if (!response.ok) throw new Error("cloud info unavailable");
      const info = await response.json();
      if (typeof info.registrationEnabled !== "boolean") throw new Error("invalid cloud info");
      statusNode.textContent = info.registrationEnabled ? "官方云 · 注册开放" : "官方云 · 暂停注册";
      const format = (value) => value.toLocaleString("zh-CN");
      const valid = (value) => Number.isSafeInteger(value) && value > 0;
      if (valid(info.maxStorageBytes)) {
        document.getElementById("quota-storage").textContent = format(info.maxStorageBytes / 1048576) + " MiB";
      }
      if (valid(info.maxActiveNotes)) document.getElementById("quota-notes").textContent = format(info.maxActiveNotes);
      if (valid(info.maxDevices)) document.getElementById("quota-devices").textContent = format(info.maxDevices);
    } catch (_) {
      statusNode.textContent = "官方云 · 状态以客户端为准";
    }
  }
  const themes = {
    sage: ["青苔绿 · 沉静自然", "青苔绿"],
    rose: ["蔷薇粉 · 温柔明亮", "蔷薇粉"],
    dark: ["深色 · 专注安静", "深色"]
  };
  const themeButtons = document.querySelectorAll("[data-theme]");
  for (const button of themeButtons) button.addEventListener("click", () => {
    const name = button.dataset.theme;
    if (!Object.prototype.hasOwnProperty.call(themes, name)) return;
    for (const b of themeButtons) b.setAttribute("aria-pressed", String(b === button));
    const path = "assets/ui-" + name + ".png";
    const image = document.getElementById("theme-image");
    image.src = path;
    image.alt = "DeskNotes " + themes[name][1] + "主题的实际客户端界面，使用演示笔记";
    document.getElementById("theme-full").href = path;
    document.getElementById("theme-caption").textContent = themes[name][0];
  });
  getCloudInfo();
  getRelease();
})();

