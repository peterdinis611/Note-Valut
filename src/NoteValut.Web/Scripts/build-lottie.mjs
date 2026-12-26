import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const out = join(dirname(fileURLToPath(import.meta.url)), "../wwwroot/lottie");
mkdirSync(out, { recursive: true });

const ink = [0.216, 0.208, 0.184, 1];
const gold = [0.937, 0.765, 0.102, 1];
const paper = [0.984, 0.969, 0.937, 1];
const forest = [0.173, 0.290, 0.243, 1];
const mute = [0.471, 0.467, 0.455, 1];

function still(value) {
  return { a: 0, k: value };
}

function keys(frames, spatial = false) {
  return {
    a: 1,
    k: frames.map((frame, index) => {
      const next = frames[index + 1];
      const item = { t: frame.t, s: frame.s };
      if (spatial) {
        item.ti = [0, 0, 0];
        item.to = [0, 0, 0];
      }
      if (next) {
        item.e = next.s;
        item.i = { x: 0.42, y: 1 };
        item.o = { x: 0.58, y: 0 };
      }
      return item;
    })
  };
}

function transform({ p = [0, 0, 0], a = [0, 0, 0], s = [100, 100, 100], r = 0, o = 100, rp, rr, rs, ro } = {}) {
  return {
    o: ro ? keys(ro) : still(o),
    r: rr ? keys(rr) : still(r),
    p: rp ? keys(rp, true) : still(p),
    a: still(a),
    s: rs ? keys(rs) : still(s)
  };
}

function group(items) {
  return {
    ty: "gr",
    it: [
      ...items,
      { ty: "tr", p: still([0, 0]), a: still([0, 0]), s: still([100, 100]), r: still(0), o: still(100) }
    ]
  };
}

function rect(w, h, radius = 0) {
  return { ty: "rc", d: 1, s: still([w, h]), p: still([0, 0]), r: still(radius) };
}

function ellipse(w, h) {
  const rx = w / 2;
  const ry = h / 2;
  const kx = rx * 0.5522847498;
  const ky = ry * 0.5522847498;
  return {
    ty: "sh",
    ks: still({
      i: [[-kx, 0], [0, -ky], [kx, 0], [0, ky]],
      o: [[kx, 0], [0, ky], [-kx, 0], [0, -ky]],
      v: [[0, -ry], [rx, 0], [0, ry], [-rx, 0]],
      c: true
    })
  };
}

function fill(color) {
  return { ty: "fl", c: still(color), o: still(100), r: 1 };
}

function stroke(color, width = 4) {
  return { ty: "st", c: still(color), o: still(100), w: still(width), lc: 2, lj: 2, ml: 4 };
}

function shapeLayer(ind, name, shapes, ks, op) {
  return {
    ddd: 0,
    ind,
    ty: 4,
    nm: name,
    sr: 1,
    ks,
    ao: 0,
    shapes,
    ip: 0,
    op,
    st: 0,
    bm: 0
  };
}

function file(name, w, h, op, layers) {
  return {
    v: "5.7.4",
    fr: 30,
    ip: 0,
    op,
    w,
    h,
    nm: name,
    ddd: 0,
    assets: [],
    layers
  };
}

const animations = {
  "vault-open": file("vault-open", 240, 240, 90, [
    shapeLayer(1, "tile", [
      group([rect(168, 168, 28), fill(forest)])
    ], transform({ p: [120, 120, 0] }), 90),
    shapeLayer(2, "door", [
      group([rect(22, 22, 4), fill(gold)]),
      group([rect(52, 52, 8), fill(forest)]),
      group([rect(118, 102, 14), fill(paper)])
    ], transform({
      p: [120, 132, 0],
      rr: [
        { t: 0, s: [0] },
        { t: 28, s: [-16] },
        { t: 52, s: [-16] },
        { t: 80, s: [0] }
      ]
    }), 90),
    shapeLayer(3, "ribbon", [
      group([rect(18, 42, 2), fill(gold)])
    ], transform({
      p: [168, 46, 0],
      ro: [
        { t: 0, s: [100] },
        { t: 30, s: [55] },
        { t: 60, s: [100] },
        { t: 90, s: [100] }
      ]
    }), 90)
  ]),
  "page-write": file("page-write", 240, 240, 80, [
    shapeLayer(1, "sheet", [
      group([rect(132, 156, 10), fill(paper), stroke(ink, 5)])
    ], transform({ p: [118, 124, 0], r: -6 }), 80),
    shapeLayer(2, "line-a", [
      group([rect(78, 6, 3), fill(mute)])
    ], transform({
      p: [112, 96, 0],
      rs: [
        { t: 0, s: [8, 100, 100] },
        { t: 18, s: [100, 100, 100] },
        { t: 80, s: [100, 100, 100] }
      ]
    }), 80),
    shapeLayer(3, "line-b", [
      group([rect(64, 6, 3), fill(mute)])
    ], transform({
      p: [106, 118, 0],
      rs: [
        { t: 10, s: [8, 100, 100] },
        { t: 30, s: [100, 100, 100] },
        { t: 80, s: [100, 100, 100] }
      ]
    }), 80),
    shapeLayer(4, "line-c", [
      group([rect(48, 6, 3), fill(gold)])
    ], transform({
      p: [98, 140, 0],
      rs: [
        { t: 22, s: [8, 100, 100] },
        { t: 42, s: [100, 100, 100] },
        { t: 80, s: [100, 100, 100] }
      ]
    }), 80),
    shapeLayer(5, "pen", [
      group([rect(10, 54, 4), fill(forest)])
    ], transform({
      p: [168, 86, 0],
      r: 28,
      rp: [
        { t: 0, s: [150, 78, 0] },
        { t: 20, s: [176, 108, 0] },
        { t: 40, s: [158, 132, 0] },
        { t: 60, s: [172, 150, 0] },
        { t: 80, s: [150, 78, 0] }
      ]
    }), 80)
  ]),
  "inbox-rest": file("inbox-rest", 240, 240, 80, [
    shapeLayer(1, "tray", [
      group([rect(108, 18, 8), fill(paper)]),
      group([rect(140, 78, 16), fill(forest)])
    ], transform({ p: [120, 148, 0] }), 80),
    shapeLayer(2, "letter", [
      group([rect(54, 5, 2), fill(gold)]),
      group([rect(92, 64, 8), fill(paper), stroke(paper, 4)])
    ], transform({
      p: [120, 92, 0],
      rp: [
        { t: 0, s: [120, 78, 0] },
        { t: 24, s: [120, 108, 0] },
        { t: 48, s: [120, 92, 0] },
        { t: 80, s: [120, 78, 0] }
      ]
    }), 80)
  ]),
  "search-sweep": file("search-sweep", 240, 240, 70, [
    shapeLayer(1, "lens", [
      group([ellipse(86, 86), stroke(paper, 10)])
    ], transform({
      p: [108, 108, 0],
      rp: [
        { t: 0, s: [96, 108, 0] },
        { t: 24, s: [124, 100, 0] },
        { t: 48, s: [108, 120, 0] },
        { t: 70, s: [96, 108, 0] }
      ]
    }), 70),
    shapeLayer(2, "handle", [
      group([rect(12, 52, 6), fill(gold)])
    ], transform({
      p: [156, 156, 0],
      r: 42,
      rp: [
        { t: 0, s: [144, 156, 0] },
        { t: 24, s: [172, 148, 0] },
        { t: 48, s: [156, 168, 0] },
        { t: 70, s: [144, 156, 0] }
      ]
    }), 70)
  ]),
  "check-stamp": file("check-stamp", 240, 240, 50, [
    shapeLayer(1, "seal", [
      group([ellipse(132, 132), fill(forest)])
    ], transform({
      p: [120, 120, 0],
      rs: [
        { t: 0, s: [70, 70, 100] },
        { t: 16, s: [108, 108, 100] },
        { t: 28, s: [100, 100, 100] },
        { t: 50, s: [100, 100, 100] }
      ]
    }), 50),
    shapeLayer(2, "tick", [
      group([
        {
          ty: "sh",
          ks: still({
            i: [[0, 0], [0, 0], [0, 0]],
            o: [[0, 0], [0, 0], [0, 0]],
            v: [[-28, 4], [-8, 26], [32, -24]],
            c: false
          })
        },
        stroke(gold, 10)
      ])
    ], transform({
      p: [120, 122, 0],
      ro: [
        { t: 0, s: [0] },
        { t: 18, s: [0] },
        { t: 32, s: [100] },
        { t: 50, s: [100] }
      ]
    }), 50)
  ]),
  "offline-pulse": file("offline-pulse", 240, 240, 80, [
    shapeLayer(1, "ring", [
      group([ellipse(128, 128), stroke(gold, 10)])
    ], transform({
      p: [120, 120, 0],
      rs: [
        { t: 0, s: [86, 86, 100] },
        { t: 40, s: [108, 108, 100] },
        { t: 80, s: [86, 86, 100] }
      ],
      ro: [
        { t: 0, s: [40] },
        { t: 40, s: [100] },
        { t: 80, s: [40] }
      ]
    }), 80),
    shapeLayer(2, "slash", [
      group([rect(10, 96, 5), fill(gold)])
    ], transform({ p: [120, 120, 0], r: 38 }), 80)
  ]),
  "database-stack": file("database-stack", 240, 240, 80, [
    shapeLayer(1, "card-a", [
      group([rect(128, 78, 12), fill(paper), stroke(ink, 4)])
    ], transform({
      p: [120, 86, 0],
      rp: [
        { t: 0, s: [120, 78, 0] },
        { t: 28, s: [120, 90, 0] },
        { t: 56, s: [120, 78, 0] },
        { t: 80, s: [120, 78, 0] }
      ]
    }), 80),
    shapeLayer(2, "card-b", [
      group([rect(128, 78, 12), fill(forest)])
    ], transform({ p: [120, 124, 0] }), 80),
    shapeLayer(3, "card-c", [
      group([rect(128, 78, 12), fill(gold)])
    ], transform({ p: [120, 162, 0] }), 80)
  ])
};

for (const [name, data] of Object.entries(animations)) {
  data.layers.reverse();
  writeFileSync(join(out, `${name}.json`), JSON.stringify(data));
}

console.log(`wrote ${Object.keys(animations).length} lottie files`);
