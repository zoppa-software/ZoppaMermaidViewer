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

async function convert(id, source) {
    const result = await mermaid.render(id, source);
    const svg = new DOMParser().parseFromString(result.svg, "image/svg+xml").documentElement;
    if (svg.localName !== "svg" || svg.namespaceURI !== "http://www.w3.org/2000/svg") {
        throw new Error("SVG の組み立てに失敗しました。");
    }
    const xml = new XMLSerializer().serializeToString(svg);
    preview.replaceChildren(document.importNode(svg, true));
    return xml;
}

if (window.chrome?.webview) {
    window.chrome.webview.addEventListener("message", async ({ data }) => {
        const { id, source } = data ?? {};
        if (typeof id !== "string" || !/^diagram_[a-f0-9]{32}$/.test(id) ||
            typeof source !== "string" || source.length > 40000) return;
        try {
            const svg = await convert(id, source);
            window.chrome.webview.postMessage({ id, ok: true, svg });
        } catch (error) {
            preview.textContent = "構文エラーなどのため、プレビューできませんでした。";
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
