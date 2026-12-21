#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { renderStairHtml } from './html-reporter.mjs';
import { fCell, nCell, writeXlsxWorkbook } from './xlsx-writer.mjs';

const roundTo = (v, d) => {
  const p = 10 ** d;
  return Math.round(Number(v || 0) * p) / p;
};

export function evaluateStairSnapshot(snap, rules, options = {}) {
  if (!snap) throw new Error('Snapshot is required.');
  const eff = JSON.parse(JSON.stringify(rules || {}));
  eff.codeLimits = eff.codeLimits || {};
  const lim = eff.codeLimits;

  if (Number.isFinite(options.finishAllowanceOverrideCm)) lim.stairFinishAllowanceCm = options.finishAllowanceOverrideCm;
  if (Number.isFinite(options.minWidthOverrideCm)) lim.minWidthCm = options.minWidthOverrideCm;

  const expectedScale = Number(eff.expectedScale || 50);
  const planPatterns = Array.isArray(eff.planTemplatePatterns) ? eff.planTemplatePatterns : [];
  const secPatterns = Array.isArray(eff.sectionTemplatePatterns) ? eff.sectionTemplatePatterns : [];
  const accKeywords = Array.isArray(eff.accessibleKeywords) ? eff.accessibleKeywords : ['無障礙', '行動不便', 'GH', 'Accessible', 'ADA'];

  const issues = [];
  const runRows = [];
  const headroomRows = [];
  const viewRows = [];

  const addIssue = (code, group, severity, codeArticle, targetName, measuredValue, limitValue, message, suggestion, viewId = -1, elementIds = [], spaceLocation = '', elementName = '') => {
    const ids = [...new Set((elementIds || []).filter((x) => Number(x) > 0))];
    issues.push({
      code, group, severity, codeArticle,
      targetName: targetName || '',
      spaceLocation: spaceLocation || '全棟 / 專案模型',
      elementName: elementName || targetName || '',
      elementIdText: ids.length ? ids.slice(0, 4).join(', ') : '-',
      measuredValue: measuredValue || '',
      limitValue: limitValue || '',
      message, suggestion, viewId, elementIds: ids
    });
  };

  if (!snap.has3DViewForHeadroom) {
    addIssue('ST-03-NO-3D-VIEW', 'ST-03', 'INFO', '3D 淨高穿測前置',
      '3D 視圖', '無可用 3D 視圖', '須有非樣板 View3D',
      '模型中未找到可供射線穿測之 3D 視圖，本次未實測梁下／上跑淨高。',
      '請先開啟或建立一張預設 3D 視圖後重跑檢核。');
  }

  for (const st of (snap.stairs || [])) {
    const acc = Boolean(st.isAccessible) || accKeywords.some((kw) => kw && String(st.label || '').toLowerCase().includes(String(kw).toLowerCase()));
    const reqW = acc ? Math.max(lim.minWidthCm || 120, lim.minAccessibleWidthCm || 120) : (lim.minWidthCm || 120);
    const maxR = acc ? (lim.maxRiserAccessibleCm || 16) : (lim.maxRiserGeneralCm || 18);
    const minT = acc ? (lim.minTreadAccessibleCm || 26) : (lim.minTreadGeneralCm || 26);
    const stSpace = st.spaceLocation || (st.baseLevel ? `${st.baseLevel}～${st.topLevel || ''}`.replace(/～$/, '') : '全棟 / 專案模型');

    for (const run of (st.runs || [])) {
      const wCm = roundTo(run.actualRunWidthCm, 1);
      const rCm = roundTo(run.riserHeightCm, 2);
      const tCm = roundTo(run.treadDepthCm, 2);
      const c2rt = roundTo(2 * rCm + tCm, 1);
      const hCm = roundTo(run.flightHeightCm, 1);
      const rTarget = `${st.label || '樓梯'} (Run#${run.runId})`;
      const rElem = `${st.label || '樓梯'} 梯段 (${run.actualRisers || 0}階)`;

      const widthBad = wCm > 0.1 && wCm < reqW - 0.1;
      const riserBad = rCm > maxR + 0.05;
      const treadBad = tCm > 0.1 && tCm < minT - 0.05;
      const comfortBad = c2rt > 1.0 && (c2rt < (lim.comfortMinCm || 55) - 0.1 || c2rt > (lim.comfortMaxCm || 65) + 0.1);
      const heightBad = hCm > (lim.maxFlightHeightCm || 400) + 0.5;

      if (widthBad) {
        addIssue('ST-01-RUN-WIDTH', 'ST-01', 'BLOCKER', '建技規 §33',
          rTarget, `${wCm.toFixed(1)} cm`, `>= ${reqW.toFixed(0)} cm`,
          '梯段實測淨寬（ActualRunWidth）低於 §33 規定寬度。',
          '請調寬梯段實際寬度（勿僅修改類型最小梯段寬度）。', -1, [st.stairId, run.runId], stSpace, rElem);
      }
      if (heightBad) {
        addIssue('ST-01-FLIGHT-HEIGHT', 'ST-01', 'WARNING', '建技規 §33 平台高差',
          rTarget, `${hCm.toFixed(1)} cm`, `<= ${(lim.maxFlightHeightCm || 400).toFixed(0)} cm`,
          '單跑直行高度超過法定平台設置門檻。',
          '請於中間增設樓梯平台。', -1, [st.stairId, run.runId], stSpace, rElem);
      }
      if (riserBad) {
        addIssue('ST-02-RISER-TOO-HIGH', 'ST-02', 'BLOCKER', acc ? '無障礙規範 302' : '建技規 §33·§34',
          rTarget, `${rCm.toFixed(2)} cm`, `<= ${maxR.toFixed(1)} cm`,
          `${acc ? '無障礙' : '一般'}梯段實際級高 R 超標！`,
          '請增加總階數以降低單階級高。', -1, [st.stairId, run.runId], stSpace, rElem);
      }
      if (treadBad) {
        addIssue('ST-02-TREAD-TOO-NARROW', 'ST-02', 'BLOCKER', acc ? '無障礙規範 302' : '建技規 §33·§34',
          rTarget, `${tCm.toFixed(2)} cm`, `>= ${minT.toFixed(1)} cm`,
          '梯段實際級深 T 不足法定最小深度！',
          '請加大實際級深。', -1, [st.stairId, run.runId], stSpace, rElem);
      }
      if (comfortBad) {
        addIssue('ST-02-COMFORT-2R-PLUS-T', 'ST-02', 'WARNING', '建技規 §34 / 無障礙 302',
          rTarget, `${c2rt.toFixed(1)} cm`, `${(lim.comfortMinCm || 55).toFixed(0)}~${(lim.comfortMaxCm || 65).toFixed(0)} cm`,
          `梯階舒適比 2R+T = ${c2rt.toFixed(1)} cm 超出標準建議區間。`,
          '建議調整級高 R 與級深 T 配比使 2R+T 落於 55~65 cm。', -1, [st.stairId, run.runId], stSpace, rElem);
      }

      const rowStatus = (widthBad || riserBad || treadBad) ? 'BLOCKER' : ((comfortBad || heightBad) ? 'WARNING' : 'PASS');
      runRows.push({
        stairId: st.stairId, runId: run.runId, stairLabel: st.label,
        kind: acc ? '無障礙樓梯' : '一般/安全梯',
        actualWidthCm: wCm, riserCm: rCm, treadCm: tCm, comfort2RPlusTCm: c2rt,
        flightHeightCm: hCm, riserCount: run.actualRisers || 0,
        formulaText: `${run.actualTreads || 0}*@${tCm.toFixed(1)}= ${((run.actualTreads || 0) * tCm).toFixed(1)}`,
        spaceLocation: stSpace,
        status: rowStatus
      });
    }

    const allowance = Number(lim.stairFinishAllowanceCm || 0);
    const minH = Number(lim.minHeadroomCm || 190);
    const warnBuf = Number(lim.headroomWarningBufferCm || 5);

    for (const hs of (st.headroomSamples || [])) {
      const netCm = roundTo((hs.measuredClearCm || 0) - allowance, 1);
      const hitDesc = `${hs.hitCategoryName || ''} ${hs.hitElementName || ''}`.trim();
      const hElem = hitDesc ? `${st.label} ↔ ${hitDesc}` : st.label;
      let hSt = 'PASS';
      if (netCm < minH - 0.1) {
        hSt = 'BLOCKER';
        addIssue('ST-03-HEADROOM-BLOCKER', 'ST-03', 'BLOCKER', '建技規 §35',
          `${st.label} ${hs.locationLabel || ''}`, `${netCm.toFixed(1)} cm`, `>= ${minH.toFixed(0)} cm`,
          `3D +Z 射線實測垂直淨高僅 ${netCm.toFixed(1)} cm（撞擊：${hs.hitCategoryName || ''} ${hs.hitElementName || ''}），低於 §35 法定 190 cm！`,
          '請調高上方大梁／樓板或調整梯段起跑位置。', -1, [st.stairId], `${stSpace} (${hs.locationLabel || ''})`, hElem);
      } else if (netCm < minH + warnBuf) {
        hSt = 'WARNING';
        addIssue('ST-03-HEADROOM-TIGHT', 'ST-03', 'WARNING', '建技規 §35 淨高預警',
          `${st.label} ${hs.locationLabel || ''}`, `${netCm.toFixed(1)} cm`, `>= ${(minH + warnBuf).toFixed(0)} cm`,
          `垂直淨高（${netCm.toFixed(1)} cm）接近 190 cm 紅線，施工粉刷／天花恐不足。`,
          '請保留足夠裝修餘裕並於剖面詳圖明確標註。', -1, [st.stairId], `${stSpace} (${hs.locationLabel || ''})`, hElem);
      }
      headroomRows.push({
        stairId: st.stairId, stairLabel: st.label, locationLabel: hs.locationLabel,
        measuredClearCm: roundTo(hs.measuredClearCm, 1),
        finishAllowanceCm: allowance,
        netClearCm: netCm, limitCm: minH,
        hitTarget: hitDesc,
        spaceLocation: stSpace,
        status: hSt
      });
    }

    if (!st.railings || st.railings.length === 0) {
      addIssue('ST-04-NO-RAILING', 'ST-04', 'INFO', '建技規 §36', st.label, '未掛載扶手', '>= 75 cm (標配 85 cm)',
        `樓梯「${st.label}」尚未偵測到附掛 Railing 元件。`, '請補繪扶手或於詳圖人工標註 85 cm。', -1, [st.stairId], stSpace, st.label);
    } else {
      for (const rl of st.railings) {
        if (rl.topRailHeightCm > 0.1 && rl.topRailHeightCm < (lim.minRailingHeightCm || 75) - 0.1) {
          addIssue('ST-04-RAILING-LOW', 'ST-04', 'BLOCKER', '建技規 §36',
            `${st.label} ${rl.name}`, `${Number(rl.topRailHeightCm).toFixed(1)} cm`, `>= ${(lim.minRailingHeightCm || 75).toFixed(0)} cm`,
            '扶手高度低於 §36 法定最低 75 cm。', '請調高 TopRailHeight 至 85 cm。', -1, [rl.railingId], stSpace, `扶手「${rl.name}」(${st.label})`);
        }
      }
    }
  }

  for (const sv of (snap.stairViews || [])) {
    const viewSpace = sv.sheetNumber ? `視圖「${sv.viewName}」/ 圖紙 ${sv.sheetNumber}` : `視圖「${sv.viewName}」`;
    const viewElem = `視圖「${sv.viewName}」(${sv.viewKind})`;
    const missing = [];
    if (sv.scale !== expectedScale) {
      missing.push(`比例 1:${sv.scale} (應 1:${expectedScale})`);
      addIssue('ST-05-WRONG-SCALE', 'ST-05', 'WARNING', '事務所製圖標準', sv.viewName, `1:${sv.scale}`, `1:${expectedScale}`,
        `樓梯詳圖視圖「${sv.viewName}」比例為 1:${sv.scale}，不符 1:${expectedScale} 標準。`, '請套用標準樓梯詳圖樣板。', sv.viewId, [], viewSpace, viewElem);
    }
    const expTmpls = sv.viewKind === 'Section' ? secPatterns : planPatterns;
    const tmplOk = Boolean(sv.templateName) && expTmpls.some((p) => String(sv.templateName).toLowerCase().includes(String(p).toLowerCase()));
    if (!tmplOk) {
      missing.push('未套用標準樣板');
      addIssue('ST-05-WRONG-TEMPLATE', 'ST-05', 'WARNING', '事務所製圖標準', sv.viewName,
        sv.templateName || '無樣板', expTmpls.join('/'),
        `視圖「${sv.viewName}」未套用標準樓梯詳圖樣板。`, '請套用標準視圖樣板。', sv.viewId, [], viewSpace, viewElem);
    }

    if (sv.viewKind === 'FloorPlan') {
      if (!sv.hasFormulaNote) missing.push('缺踏數公式(N*@T)');
      if (!sv.hasRadiusNote) missing.push('缺平台迴轉半徑(R=)');
      if (!sv.hasSpotElevation) missing.push('缺定點高程');
      if (sv.hasAccessibleKeyword && !sv.hasAccessible30Note) missing.push('缺無障礙扶手30cm延伸');
    } else if (sv.viewKind === 'Section') {
      if (!sv.hasHeadroomNote) missing.push('缺垂直淨高標註');
      if (!sv.hasHandrailNote) missing.push('缺扶手高度(85)');
      if (sv.isDependent && !sv.hasConnectorNote) missing.push('缺接圖標示(接①/②)');
    }

    if (missing.length > 0 && (sv.viewKind === 'FloorPlan' || sv.viewKind === 'Section')) {
      addIssue('ST-06-MISSING-ANNOTATIONS', 'ST-06', 'WARNING', 'AR5/A5 詳圖必標',
        sv.viewName, missing.join('、'), '應完整標註',
        `樓梯詳圖「${sv.viewName}」缺漏標準標註：${missing.join('、')}。`,
        '請使用「標準標註 輔助生成」精靈一鍵補齊。', sv.viewId, [], viewSpace, viewElem);
    }

    viewRows.push({
      viewId: sv.viewId, viewName: sv.viewName, viewKind: sv.viewKind,
      sheetNumber: sv.sheetNumber || '', scale: sv.scale,
      templateName: sv.templateName || '(無)',
      missingItemsText: missing.length === 0 ? '全部齊備' : missing.join('、'),
      status: missing.length > 0 ? 'WARNING' : 'PASS'
    });
  }

  return {
    meta: {
      documentTitle: snap.documentTitle || 'RevitProject',
      profileName: eff.profileName || '樓梯詳圖標準',
      generatedAt: new Date().toISOString().replace('T', ' ').slice(0, 19)
    },
    summary: {
      stairCount: (snap.stairs || []).length,
      runCount: runRows.length,
      minActualWidthCm: runRows.length ? Math.min(...runRows.map((r) => r.actualWidthCm)) : 0,
      maxRiserCm: runRows.length ? Math.max(...runRows.map((r) => r.riserCm)) : 0,
      minHeadroomCm: headroomRows.length ? Math.min(...headroomRows.map((h) => h.netClearCm)) : 0,
      stairViewCount: viewRows.length,
      blockerCount: issues.filter((i) => i.severity === 'BLOCKER').length,
      warningCount: issues.filter((i) => i.severity === 'WARNING').length,
      infoCount: issues.filter((i) => i.severity === 'INFO').length
    },
    issues, runRows, headroomRows, viewRows
  };
}

export function exportStairXlsx(res, filePath) {
  const runs = res.runRows || [];
  const hrs = res.headroomRows || [];
  const views = res.viewRows || [];
  const issues = res.issues || [];
  const s = res.summary || {};

  const sheet1 = {
    name: '01_樓梯總覽摘要',
    enableAutoFilter: false,
    columns: [{ header: '檢核指標', width: 26 }, { header: '數值', width: 22 }, { header: '說明', width: 46 }],
    rows: [
      ['專案名稱', res.meta.documentTitle, '目前模型'],
      ['規則標準', res.meta.profileName, '建技規 §33-36 & AR5/A5 1:50 標準'],
      ['樓梯 / 梯段總數', `${s.stairCount} / ${s.runCount}`, '實寬依 ActualRunWidth 讀取'],
      ['最小梯段淨寬 (cm)', runs.length ? fCell(`MIN('02_梯段幾何檢核'!D2:D${runs.length + 1})`, s.minActualWidthCm, 6) : s.minActualWidthCm, '建技規 §33'],
      ['最不利 3D 淨高 (cm)', hrs.length ? fCell(`MIN('03_3D淨高穿測明細'!F2:F${hrs.length + 1})`, s.minHeadroomCm, 6) : s.minHeadroomCm, '建技規 §35 (>= 190 cm)'],
      ['BLOCKER / WARNING 數量', `${s.blockerCount} / ${s.warningCount}`, '請優先排除所有 BLOCKER']
    ]
  };

  const sheet2 = {
    name: '02_梯段幾何檢核',
    columns: [
      { header: '樓梯名稱', width: 24 }, { header: '類型', width: 14 }, { header: '階數', width: 8 },
      { header: '實測淨寬(cm)', width: 14 }, { header: '級高 R(cm)', width: 12 }, { header: '級深 T(cm)', width: 12 },
      { header: '2R+T 舒適比', width: 14 }, { header: '直跑高差(cm)', width: 14 }, { header: '級深算式', width: 18 }, { header: '狀態', width: 10 }, { header: '所在空間', width: 24 }
    ],
    rows: runs.map((r, i) => {
      const rowNo = i + 2;
      return [
        r.stairLabel, r.kind, r.riserCount,
        nCell(r.actualWidthCm, 6), nCell(r.riserCm, 6), nCell(r.treadCm, 6),
        fCell(`2*E${rowNo}+F${rowNo}`, r.comfort2RPlusTCm, 6),
        nCell(r.flightHeightCm, 6), r.formulaText, r.status, r.spaceLocation || ''
      ];
    })
  };

  const sheet3 = {
    name: '03_3D淨高穿測明細',
    columns: [
      { header: '樓梯名稱', width: 24 }, { header: '測站位置', width: 20 }, { header: '撞擊構造物', width: 26 },
      { header: '模型實測淨高(cm)', width: 16 }, { header: '裝修粉刷預扣(cm)', width: 16 }, { header: '淨有效高(cm)', width: 14 },
      { header: '規範下限(cm)', width: 14 }, { header: '狀態', width: 10 }, { header: '所在空間', width: 24 }
    ],
    rows: hrs.map((h, i) => {
      const rowNo = i + 2;
      return [
        h.stairLabel, h.locationLabel, h.hitTarget,
        nCell(h.measuredClearCm, 6), nCell(h.finishAllowanceCm, 6),
        fCell(`D${rowNo}-E${rowNo}`, h.netClearCm, 6),
        nCell(h.limitCm, 6), h.status, h.spaceLocation || ''
      ];
    })
  };

  const sheet4 = {
    name: '04_詳圖視圖與標註檢核',
    columns: [
      { header: '視圖名稱', width: 28 }, { header: '類型', width: 12 }, { header: '圖號', width: 12 },
      { header: '比例', width: 10 }, { header: '視圖樣板', width: 22 }, { header: '缺漏項', width: 32 }, { header: '狀態', width: 10 }
    ],
    rows: views.map((v) => [v.viewName, v.viewKind, v.sheetNumber, `1:${v.scale}`, v.templateName, v.missingItemsText, v.status])
  };

  const sheet5 = {
    name: '05_待修正簽核清單',
    columns: [
      { header: '代碼', width: 22 }, { header: '嚴重度', width: 12 }, { header: '法規依據', width: 16 },
      { header: '所在空間', width: 24 }, { header: '元件名稱', width: 26 }, { header: '實測值', width: 16 }, { header: '標準值', width: 16 },
      { header: '問題說明', width: 38 }, { header: '處置建議', width: 34 }
    ],
    rows: issues.map((it) => [it.code, it.severity, it.codeArticle, it.spaceLocation, it.elementName, it.measuredValue, it.limitValue, it.message, it.suggestion])
  };

  writeXlsxWorkbook(filePath, [sheet1, sheet2, sheet3, sheet4, sheet5]);
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'))) {
  const args = process.argv.slice(2);
  const getArg = (k) => { const idx = args.indexOf(k); return idx >= 0 ? args[idx + 1] : ''; };
  const inputFile = getArg('--input');
  const rulesFile = getArg('--rules');
  if (!inputFile || !rulesFile) {
    console.error('用法: node stair-audit-engine.mjs --input <snapshot.json> --rules <rules.json> [--html out.html] [--xlsx out.xlsx]');
    process.exit(1);
  }
  const snap = JSON.parse(fs.readFileSync(inputFile, 'utf8'));
  const rules = JSON.parse(fs.readFileSync(rulesFile, 'utf8'));
  const res = evaluateStairSnapshot(snap, rules);
  const htmlOut = getArg('--html');
  const xlsxOut = getArg('--xlsx');
  if (htmlOut) fs.writeFileSync(htmlOut, renderStairHtml(res), 'utf8');
  if (xlsxOut) exportStairXlsx(res, xlsxOut);
  console.log(JSON.stringify(res.summary, null, 2));
}
