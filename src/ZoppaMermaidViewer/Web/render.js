"use strict";

const preview = document.getElementById("preview");

mermaid.initialize({
    startOnLoad: false,
    securityLevel: "strict",
    suppressErrorRendering: true,
    htmlLabels: false,
    maxTextSize: 40000,
    fontFamily: '"Yu Gothic UI", "Meiryo", system-ui, sans-serif'
});

let pendingDiagram;

window.zoomDiagram = function (percent, svg = preview.querySelector("svg")) {
    if (!svg) return;
    const width = svg.viewBox.baseVal.width;
    svg.style.width = percent + "%";
    svg.style.maxWidth = width > 0 ? width * percent / 100 + "px" : "none";
    svg.style.height = "auto";
};

window.showDiagram = function (id, percent) {
    if (pendingDiagram?.id !== id) return false;
    window.zoomDiagram(percent, pendingDiagram.svg);
    preview.replaceChildren(pendingDiagram.svg);
    pendingDiagram = null;
    return true;
};

async function convert(id, source, deferDisplay = false) {
    const result = await mermaid.render(id, source);
    const svg = new DOMParser().parseFromString(result.svg, "image/svg+xml").documentElement;
    if (svg.localName !== "svg" || svg.namespaceURI !== "http://www.w3.org/2000/svg") {
        throw new Error("SVG の組み立てに失敗しました。");
    }
    const xml = new XMLSerializer().serializeToString(svg);
    const node = document.importNode(svg, true);
    if (deferDisplay) pendingDiagram = { id, svg: node };
    else preview.replaceChildren(node);
    return xml;
}

if (window.chrome?.webview) {
    window.chrome.webview.addEventListener("message", async ({ data }) => {
        const { id, source } = data ?? {};
        if (typeof id !== "string" || !/^diagram_[a-f0-9]{32}$/.test(id) ||
            typeof source !== "string" || source.length > 40000) return;
        try {
            const svg = await convert(id, source, data.deferDisplay);
            window.chrome.webview.postMessage({ id, ok: true, svg });
        } catch (error) {
            window.chrome.webview.postMessage({ id, ok: false, error: error?.message ?? String(error) });
        }
    });
}
window.exportPreviewPng = async function () {
    const diagram = preview.querySelector("svg");
    if (!diagram) throw new Error("プレビューする図がありません。");

    const viewBox = diagram.viewBox.baseVal;
    const bounds = diagram.getBoundingClientRect();
    const width = viewBox.width || bounds.width;
    const height = viewBox.height || bounds.height;
    if (!(width > 0 && height > 0)) throw new Error("図の大きさを取得できませんでした。");

    const scale = Math.min(2, 4096 / Math.max(width, height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(width * scale));
    canvas.height = Math.max(1, Math.round(height * scale));

    const svg = diagram.cloneNode(true);
    if (!viewBox.width || !viewBox.height) svg.setAttribute("viewBox", `0 0 ${width} ${height}`);
    svg.setAttribute("width", String(canvas.width));
    svg.setAttribute("height", String(canvas.height));
    for (const property of ["width", "height", "max-width", "max-height"]) {
        svg.style.removeProperty(property);
    }

    const xml = new XMLSerializer().serializeToString(svg);
    // プレビューの Content Security Policy が許可する data: URL を使う。
    const image = new Image();
    image.src = "data:image/svg+xml;charset=utf-8," + encodeURIComponent(xml);
    await image.decode();
    canvas.getContext("2d").drawImage(image, 0, 0, canvas.width, canvas.height);
    return canvas.toDataURL("image/png");
};
window.rendererReady = true;
