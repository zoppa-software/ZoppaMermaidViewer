"use strict";

// WebView2 が解決した CSS と座標変換を使い、表示倍率に依存しない SVG 座標に戻す。
window.excelShapes = function () {
    const svg = document.querySelector("#preview > svg");
    if (!svg) return [];
    const inverse = svg.getScreenCTM().inverse();
    const shapes = [];
    const nodes = new Map();

    function color(value) {
        const rgb = /^rgba?\((\d+),\s*(\d+),\s*(\d+)(?:,\s*([\d.]+))?\)/.exec(value);
        if (!rgb || rgb[4] === "0") return null;
        return rgb.slice(1, 4).map(n => Number(n).toString(16).padStart(2, "0")).join("").toUpperCase();
    }

    for (const el of svg.querySelectorAll("rect,circle,ellipse,line,path,polygon,polyline,text,foreignObject")) {
        if (el.closest("defs,marker,clipPath,mask,pattern,symbol") || !el.checkVisibility({opacityProperty:true})) continue;
        const style = getComputedStyle(el);
        if (style.visibility !== "visible") continue;
        const matrix = inverse.multiply(el.getScreenCTM());
        const box = el.getBBox();
        if (!box.width && !box.height) continue;
        const point = (x, y) => new DOMPoint(x, y).matrixTransform(matrix);
        const corners = [point(box.x, box.y), point(box.x + box.width, box.y),
            point(box.x + box.width, box.y + box.height), point(box.x, box.y + box.height)];
        const xs = corners.map(p => p.x), ys = corners.map(p => p.y);
        const shape = {
            x: Math.min(...xs), y: Math.min(...ys),
            width: Math.max(...xs) - Math.min(...xs), height: Math.max(...ys) - Math.min(...ys),
            fill: +style.fillOpacity ? color(style.fill) : null,
            stroke: +style.strokeOpacity ? color(style.stroke) : null,
            weight: parseFloat(style.strokeWidth),
            dashed: el.classList.contains("edge-pattern-dotted") ||
                (!el.classList.contains("edge-pattern-solid") && style.strokeDasharray !== "none"),
            arrowStart: style.markerStart !== "none", arrowEnd: style.markerEnd !== "none"
        };
        const node = el.closest("g.node");
        if (el.localName === "text" || el.localName === "foreignObject") {
            const rows = [...el.querySelectorAll("tspan.row")];
            const html = el.querySelector("div");
            const text = (html?.innerText ?? (rows.length ? rows.map(t => t.textContent).join("\n") : el.textContent)).trim();
            if (!text) continue;
            // シーケンス図では親の text に参加者枠の背景色、tspan に文字色が指定される。
            const font = getComputedStyle(html || el.querySelector("tspan") || el);
            const label = {text, ink: color(html ? font.color : font.fill) || "253248",
                size: parseFloat(font.fontSize) * Math.hypot(matrix.c, matrix.d), bold: +font.fontWeight >= 600};
            const parent = nodes.get(node);
            if (parent && !parent.text && Math.abs(parent.x + parent.width/2 - shape.x - shape.width/2) < 3 &&
                Math.abs(parent.y + parent.height/2 - shape.y - shape.height/2) < 5) {
                Object.assign(parent, label);
            } else {
                shapes.push({...shape, ...label, kind:"text", fill:null, stroke:null,
                    x:shape.x-5, y:shape.y-3, width:shape.width+10, height:shape.height+6});
            }
            continue;
        }
        if (!shape.stroke && !shape.fill) continue;
        switch (el.localName) {
            case "rect":
                shape.kind = el.rx.baseVal.value || el.ry.baseVal.value ? "roundRect" : "rect";
                break;
            case "ellipse": case "circle":
                shape.kind = "ellipse";
                break;
            default: {
                shape.kind = "custom";
                shape.matrix = [matrix.a, matrix.b, matrix.c, matrix.d, matrix.e, matrix.f];
                if (el.localName === "path") {
                    shape.path = el.getAttribute("d");
                    if (!shape.path) continue;
                } else if (el.localName === "line") {
                    shape.path = "M" + el.x1.baseVal.value + "," + el.y1.baseVal.value +
                        " L" + el.x2.baseVal.value + "," + el.y2.baseVal.value;
                    shape.fill = null;
                } else {
                    const pts = [...el.points];
                    if (pts.length < 2) continue;
                    shape.path = "M" + pts.map(p => p.x + "," + p.y).join(" L") + (el.localName === "polygon" ? " Z" : "");
                    if (pts.length === 4 && pts.every(p => Math.abs(p.x-box.x-box.width/2) < 0.01 ||
                        Math.abs(p.y-box.y-box.height/2) < 0.01)) shape.kind = "diamond";
                }
                break;
            }
        }
        if (node && el.classList.contains("label-container")) nodes.set(node, shape);
        if (shape.kind === "custom" && (el.classList.contains("flowchart-link") ||
            shape.arrowStart || shape.arrowEnd || el.localName === "line")) {
            const endpoint = length => {
                const p = el.getPointAtLength(length).matrixTransform(matrix);
                return [p.x, p.y];
            };
            shape.ends = [endpoint(0), endpoint(el.getTotalLength())];
        }
        shapes.push(shape);
    }
    // Excel の標準図形の接続点は上、左、下、右の順。
    const sites = [];
    for (const node of nodes.values()) {
        if (!["rect", "roundRect", "ellipse", "diamond"].includes(node.kind)) continue;
        const id = shapes.indexOf(node) + 2;
        const {x, y, width:w, height:h} = node;
        [[x+w/2,y], [x,y+h/2], [x+w/2,y+h], [x+w,y+h/2]].forEach(([x,y], index) =>
            sites.push({id, index, x, y}));
    }
    for (const edge of shapes.filter(s => s.ends)) {
        edge.connections = edge.ends.map(([x,y]) => {
            let best = 7, match = null;
            for (const site of sites) {
                const distance = Math.hypot(x-site.x, y-site.y);
                if (distance < best) {
                    best = distance;
                    match = [site.id, site.index];
                }
            }
            return match;
        });
        // Excel のコネクタは両端の座標と反転方向で配置する。
        const [[x1,y1],[x2,y2]] = edge.ends;
        const dx = x2-x1, dy = y2-y1;
        const w = Math.abs(dx), h = Math.abs(dy);
        const outside = edge.width > w+1 || edge.height > h+1;
        if (outside && (w < 1 || h < 1)) {
            // 同じ軸に戻るループは、始点・終点だけでは形を再現できない。
            delete edge.connections;
            continue;
        }
        edge.kind = w < 1 || h < 1 ? "straightConnector1" : "bentConnector3";
        if (outside) {
            const turn = edge.y < Math.min(y1,y2)-1 ? edge.y : edge.y+edge.height;
            edge.kind = "bentConnector5";
            edge.adjustments = [10000, Math.round(100000*(turn-y1)/dy), 90000];
        }
        Object.assign(edge, {x:Math.min(x1,x2), y:Math.min(y1,y2), width:w, height:h,
            flipH:dx < 0, flipV:dy < 0, fill:null});
        delete edge.ends;
    }
    return shapes;
};
