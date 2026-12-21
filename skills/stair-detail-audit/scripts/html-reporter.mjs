export function escHtml(val) {
  return String(val ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export function renderStairHtml(res) {
  const m = res.meta || {};
  const s = res.summary || {};
  const issueRows = (res.issues || []).map((it) => `
    <tr>
      <td><span class="sev sev-${escHtml(it.severity)}">${escHtml(it.severity)}</span></td>
      <td>${escHtml(it.group)}</td>
      <td>${escHtml(it.codeArticle)}</td>
      <td>${escHtml(it.spaceLocation)}</td>
      <td>${escHtml(it.elementName)}</td>
      <td><strong>${escHtml(it.measuredValue)}</strong></td>
      <td>${escHtml(it.limitValue)}</td>
      <td>${escHtml(it.message)}</td>
      <td>${escHtml(it.suggestion)}</td>
    </tr>`).join('');

  const runRows = (res.runRows || []).map((r) => `
    <tr>
      <td>${escHtml(r.stairLabel)}</td>
      <td>${escHtml(r.kind)}</td>
      <td>${Number(r.actualWidthCm).toFixed(1)}</td>
      <td>${Number(r.riserCm).toFixed(2)}</td>
      <td>${Number(r.treadCm).toFixed(1)}</td>
      <td>${Number(r.comfort2RPlusTCm).toFixed(1)}</td>
      <td>${Number(r.flightHeightCm).toFixed(1)}</td>
      <td>${escHtml(r.formulaText)}</td>
      <td>${escHtml(r.spaceLocation)}</td>
      <td><span class="sev sev-${escHtml(r.status)}">${escHtml(r.status)}</span></td>
    </tr>`).join('');

  const hrRows = (res.headroomRows || []).map((h) => `
    <tr>
      <td>${escHtml(h.stairLabel)}</td>
      <td>${escHtml(h.locationLabel)}</td>
      <td>${Number(h.measuredClearCm).toFixed(1)}</td>
      <td>${Number(h.finishAllowanceCm).toFixed(1)}</td>
      <td><strong>${Number(h.netClearCm).toFixed(1)}</strong></td>
      <td>${Number(h.limitCm).toFixed(0)}</td>
      <td>${escHtml(h.hitTarget)}</td>
      <td>${escHtml(h.spaceLocation)}</td>
      <td><span class="sev sev-${escHtml(h.status)}">${escHtml(h.status)}</span></td>
    </tr>`).join('');

  const viewRows = (res.viewRows || []).map((v) => `
    <tr>
      <td>${escHtml(v.viewName)}</td>
      <td>${escHtml(v.viewKind)}</td>
      <td>${escHtml(v.sheetNumber)}</td>
      <td>1:${Number(v.scale)}</td>
      <td>${escHtml(v.templateName)}</td>
      <td>${escHtml(v.missingItemsText)}</td>
      <td><span class="sev sev-${escHtml(v.status)}">${escHtml(v.status)}</span></td>
    </tr>`).join('');

  return `<!DOCTYPE html>
<html lang="zh-Hant">
<head>
<meta charset="UTF-8" />
<title>樓梯詳圖法規與 3D 淨高 QA 儀表板 - ${escHtml(m.documentTitle)}</title>
<style>
  body { font-family: "Microsoft JhengHei", "Segoe UI", sans-serif; margin: 0; background: #f8fafc; color: #0f172a; }
  .hero { background: #0f172a; color: #fff; padding: 20px 28px; }
  .hero h1 { margin: 0; font-size: 20px; }
  .hero p { margin: 6px 0 0; color: #94a3b8; font-size: 13px; }
  .wrap { max-width: 1240px; margin: 18px auto; padding: 0 18px; }
  .kpis { display: grid; grid-template-columns: repeat(5, 1fr); gap: 12px; margin-bottom: 18px; }
  .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 8px; padding: 14px; }
  .card .lbl { font-size: 12px; color: #64748b; }
  .card .val { font-size: 22px; font-weight: 700; margin-top: 4px; }
  h2 { font-size: 15px; margin: 18px 0 8px; color: #1e293b; }
  table { width: 100%; border-collapse: collapse; background: #fff; border: 1px solid #e2e8f0; font-size: 13px; }
  th, td { border-bottom: 1px solid #e2e8f0; padding: 8px 10px; text-align: left; }
  th { background: #f1f5f9; font-weight: 700; }
  .sev { padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 700; }
  .sev-BLOCKER { background: #fee2e2; color: #b91c1c; }
  .sev-WARNING { background: #fef3c7; color: #b45309; }
  .sev-INFO { background: #e0f2fe; color: #0369a1; }
  .sev-PASS { background: #dcfce7; color: #15803d; }
</style>
</head>
<body>
  <div class="hero">
    <h1>樓梯詳圖法規與 3D 淨高 QA 儀表板</h1>
    <p>專案：${escHtml(m.documentTitle)} ｜ 規則：${escHtml(m.profileName)} ｜ 產出時間：${escHtml(m.generatedAt)}</p>
  </div>
  <div class="wrap">
    <div class="kpis">
      <div class="card"><div class="lbl">樓梯 / 梯段總數</div><div class="val">${Number(s.stairCount || 0)} / ${Number(s.runCount || 0)}</div></div>
      <div class="card"><div class="lbl">最小實測梯寬</div><div class="val">${Number(s.minActualWidthCm || 0).toFixed(1)} cm</div></div>
      <div class="card"><div class="lbl">最高實測級高 R</div><div class="val">${Number(s.maxRiserCm || 0).toFixed(2)} cm</div></div>
      <div class="card"><div class="lbl">最低 3D 淨高</div><div class="val">${Number(s.minHeadroomCm || 0).toFixed(1)} cm</div></div>
      <div class="card"><div class="lbl">BLOCKER / WARNING</div><div class="val">${Number(s.blockerCount || 0)} / ${Number(s.warningCount || 0)}</div></div>
    </div>

    <h2>1. 待修正問題清單</h2>
    <table><thead><tr><th>嚴重度</th><th>群組</th><th>法規</th><th>所在空間</th><th>元件名稱</th><th>實測</th><th>規範</th><th>說明</th><th>建議</th></tr></thead><tbody>${issueRows}</tbody></table>

    <h2>2. 梯段幾何與 2R+T 檢核</h2>
    <table><thead><tr><th>樓梯</th><th>類型</th><th>寬(cm)</th><th>R(cm)</th><th>T(cm)</th><th>2R+T</th><th>高差(cm)</th><th>算式</th><th>所在空間</th><th>狀態</th></tr></thead><tbody>${runRows}</tbody></table>

    <h2>3. 3D 淨高射線穿測明細</h2>
    <table><thead><tr><th>樓梯</th><th>測站</th><th>模型淨高</th><th>粉刷預扣</th><th>淨有效高</th><th>基準</th><th>撞擊構造物</th><th>所在空間</th><th>狀態</th></tr></thead><tbody>${hrRows}</tbody></table>

    <h2>4. 詳圖視圖與標準標註檢核</h2>
    <table><thead><tr><th>視圖名稱</th><th>類型</th><th>圖號</th><th>比例</th><th>樣板</th><th>缺漏標註</th><th>狀態</th></tr></thead><tbody>${viewRows}</tbody></table>
  </div>
</body>
</html>`;
}
