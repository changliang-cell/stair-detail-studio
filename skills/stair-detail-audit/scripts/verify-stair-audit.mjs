#!/usr/bin/env node
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { validateStairRulesObject } from './validate-rules.mjs';
import { evaluateStairSnapshot, exportStairXlsx } from './stair-audit-engine.mjs';
import { renderStairHtml } from './html-reporter.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rulesDir = path.resolve(__dirname, '..', 'rules');
let assertions = 0;
const ok = (cond, msg) => { assertions++; assert.ok(cond, msg); };

// 1. Validate all 3 JSON rule files
for (const fname of ['tw-stair-dd-ar5.preset.json', 'tw-stair-permit-a5.preset.json', 'project-stair-profile.template.json']) {
  const obj = JSON.parse(fs.readFileSync(path.join(rulesDir, fname), 'utf8'));
  const errs = validateStairRulesObject(obj);
  ok(errs.length === 0, `${fname} should validate cleanly: ${errs.join('; ')}`);
}

const ar5 = JSON.parse(fs.readFileSync(path.join(rulesDir, 'tw-stair-dd-ar5.preset.json'), 'utf8'));

// 2. Parity test across ST-01..ST-06
const snap = {
  documentTitle: 'StairNode_<script>xss()</script>.rvt',
  has3DViewForHeadroom: true,
  stairs: [
    {
      stairId: 101, label: '樓梯 AB', isAccessible: false,
      runs: [{ runId: 1001, actualRunWidthCm: 130, riserHeightCm: 17.5, treadDepthCm: 27, actualRisers: 10, actualTreads: 9, flightHeightCm: 175 }],
      headroomSamples: [{ stairId: 101, locationLabel: '中段', measuredClearCm: 215, hitCategoryName: '樓板', hitElementName: '2FSlab' }],
      railings: [{ railingId: 501, name: 'H85', topRailHeightCm: 85 }]
    },
    {
      stairId: 202, label: '無障礙樓梯 GH', isAccessible: true,
      runs: [{ runId: 2001, actualRunWidthCm: 112, riserHeightCm: 16.8, treadDepthCm: 24, actualRisers: 12, actualTreads: 11, flightHeightCm: 410 }],
      headroomSamples: [{ stairId: 202, locationLabel: '起點', measuredClearCm: 185, hitCategoryName: '結構梁', hitElementName: 'B1' }],
      railings: [{ railingId: 502, name: 'LowRail', topRailHeightCm: 72 }]
    }
  ],
  stairViews: [
    {
      viewId: 901, viewName: 'DD 樓梯AB 1F', viewKind: 'FloorPlan', sheetNumber: 'AR5-01A',
      scale: 50, templateName: '細設樓梯平面圖 1/50', isDependent: false,
      hasFormulaNote: true, hasRadiusNote: true, hasSpotElevation: true
    },
    {
      viewId: 902, viewName: 'DD 樓梯GH 無障礙 1F', viewKind: 'FloorPlan', sheetNumber: 'AR5-02A',
      scale: 100, templateName: '預設平面', isDependent: false,
      hasAccessibleKeyword: true, hasFormulaNote: false, hasRadiusNote: false, hasSpotElevation: false, hasAccessible30Note: false
    },
    {
      viewId: 903, viewName: 'DD 樓梯AB 剖面圖 - 從屬 1', viewKind: 'Section', sheetNumber: 'AR5-01C',
      scale: 50, templateName: '細設樓梯剖面', isDependent: true,
      hasHeadroomNote: false, hasHandrailNote: true, hasConnectorNote: false
    }
  ]
};

const res = evaluateStairSnapshot(snap, ar5);
const hasCode = (c) => res.issues.some((i) => i.code === c);
ok(hasCode('ST-01-RUN-WIDTH'), 'ST-01-RUN-WIDTH');
ok(hasCode('ST-01-FLIGHT-HEIGHT'), 'ST-01-FLIGHT-HEIGHT');
ok(hasCode('ST-02-RISER-TOO-HIGH'), 'ST-02-RISER-TOO-HIGH');
ok(hasCode('ST-02-TREAD-TOO-NARROW'), 'ST-02-TREAD-TOO-NARROW');
ok(hasCode('ST-03-HEADROOM-BLOCKER'), 'ST-03-HEADROOM-BLOCKER');
ok(hasCode('ST-04-RAILING-LOW'), 'ST-04-RAILING-LOW');
ok(hasCode('ST-05-WRONG-SCALE'), 'ST-05-WRONG-SCALE');
ok(hasCode('ST-05-WRONG-TEMPLATE'), 'ST-05-WRONG-TEMPLATE');
ok(hasCode('ST-06-MISSING-ANNOTATIONS'), 'ST-06-MISSING-ANNOTATIONS');
ok(res.viewRows.find((v) => v.viewId === 901).status === 'PASS', 'View 901 PASS');
ok(res.issues.every((i) => i.spaceLocation && i.elementName), 'All issues have spaceLocation & elementName');

// 3. HTML offline & XSS verification
const html = renderStairHtml(res);
ok(html.includes('<th>所在空間</th>') && html.includes('<th>元件名稱</th>'), 'HTML includes 所在空間 & 元件名稱 columns');
ok(!html.includes('http://') && !html.includes('https://'), 'HTML has zero external URLs');
ok(!html.includes('<script>xss()</script>') && html.includes('&lt;script&gt;xss()&lt;/script&gt;'), 'HTML escapes XSS');

// 4. XLSX deflate unpack & formula verification
const tmpXlsx = path.join(os.tmpdir(), `stair_node_verify_${Date.now()}.xlsx`);
try {
  exportStairXlsx(res, tmpXlsx);
  const buf = fs.readFileSync(tmpXlsx);
  let pos = 0;
  const unzipped = new Map();
  while (pos + 30 <= buf.length && buf.readUInt32LE(pos) === 0x04034b50) {
    const compSize = buf.readUInt32LE(pos + 18);
    const nameLen = buf.readUInt16LE(pos + 26);
    const extraLen = buf.readUInt16LE(pos + 28);
    const name = buf.toString('utf8', pos + 30, pos + 30 + nameLen);
    const dataStart = pos + 30 + nameLen + extraLen;
    const raw = zlib.inflateRawSync(buf.subarray(dataStart, dataStart + compSize)).toString('utf8');
    unzipped.set(name, raw);
    pos = dataStart + compSize;
  }
  ok(unzipped.has('xl/workbook.xml'), 'workbook.xml unpacked');
  ok(unzipped.get('xl/worksheets/sheet1.xml').includes("MIN('02_梯段幾何檢核'!D2:D"), 'Sheet1 MIN formula');
  ok(unzipped.get('xl/worksheets/sheet2.xml').includes('<f>2*E2+F2</f>'), 'Sheet2 2R+T formula');
  ok(unzipped.get('xl/worksheets/sheet3.xml').includes('<f>D2-E2</f>'), 'Sheet3 net headroom formula');
} finally {
  if (fs.existsSync(tmpXlsx)) fs.unlinkSync(tmpXlsx);
}

console.log(`ALL ${assertions} NODEJS STAIR-DETAIL-STUDIO ASSERTIONS PASSED.`);
