using System;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairHtmlExporter
    {
        private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

        public static void Export(StairAuditResult res, string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, Render(res), new UTF8Encoding(false));
        }

        public static string Render(StairAuditResult res)
        {
            StairAuditMeta m = res.Meta ?? new StairAuditMeta();
            StairAuditSummary s = res.Summary ?? new StairAuditSummary();
            string embedded = JsonConvert.SerializeObject(res).Replace("</", "<\\/");
            string statusLabel = s.BlockerCount > 0 ? "不符法規 (含 BLOCKER)" : (s.WarningCount > 0 ? "須圖面複核 (WARNING)" : "詳圖合規 (PASS)");
            string statusCls = s.BlockerCount > 0 ? "pill-b" : (s.WarningCount > 0 ? "pill-w" : "pill-p");

            return @"<!DOCTYPE html><html lang=""zh-Hant""><head><meta charset=""UTF-8""><title>樓梯詳圖 QA — " + Esc(m.DocumentTitle) + @"</title>
<style>
:root{--bg:#f8fafc;--sf:#fff;--bd:#e2e8f0;--tx:#0f172a;--mu:#64748b;--ac:#7c3aed}
*{box-sizing:border-box}body{margin:0;font-family:""Microsoft JhengHei"",""Segoe UI"",sans-serif;background:var(--bg);color:var(--tx);padding:20px}
.hdr{background:linear-gradient(135deg,#312e81,#5b21b6);color:#fff;padding:20px 24px;border-radius:14px;display:flex;justify-content:space-between;align-items:center}
.pill{padding:5px 12px;border-radius:999px;font-weight:700;font-size:12px}
.pill-b{background:#fee2e2;color:#991b1b}.pill-w{background:#fef3c7;color:#92400e}.pill-p{background:#dcfce7;color:#166534}.pill-i{background:#dbeafe;color:#1e40af}
.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px;margin:16px 0}
.k{background:#fff;border:1px solid var(--bd);border-radius:10px;padding:12px 14px}.kt{font-size:12px;color:var(--mu)}.kv{font-size:22px;font-weight:800}
table{width:100%;border-collapse:collapse;background:#fff;font-size:13px}th,td{border:1px solid var(--bd);padding:8px 10px;text-align:left}th{background:#f1f5f9}.num{text-align:right;font-family:Consolas,monospace}
.tabs{display:flex;gap:8px;margin:12px 0}.tb{border:none;background:#e2e8f0;padding:8px 14px;border-radius:8px;cursor:pointer;font-weight:700}.tb.active{background:var(--ac);color:#fff}
.pane{display:none}.pane.active{display:block}
</style></head><body>
<div class=""hdr""><div><h1 style=""margin:0 0 4px;font-size:20px"">樓梯詳圖法規與圖面 QA 儀表板（§33–§36 · AR5/A5 1:50）</h1><div style=""font-size:12px;color:#ddd6fe"">專案：" + Esc(m.DocumentTitle) + @" ｜ 規則：" + Esc(m.ProfileName) + @" ｜ " + Esc(m.GeneratedAt) + @"</div></div><span class=""pill " + statusCls + @""">" + statusLabel + @"</span></div>
<div class=""kpis"">
  <div class=""k""><div class=""kt"">樓梯 / 梯段數</div><div class=""kv"">" + s.StairCount + @" / " + s.RunCount + @"</div></div>
  <div class=""k""><div class=""kt"">最小梯段實寬 (§33)</div><div class=""kv"">" + s.MinActualWidthCm.ToString("F1", CultureInfo.InvariantCulture) + @" cm</div></div>
  <div class=""k""><div class=""kt"">最大實測級高 R</div><div class=""kv"">" + s.MaxRiserCm.ToString("F2", CultureInfo.InvariantCulture) + @" cm</div></div>
  <div class=""k""><div class=""kt"">最不利 3D 淨高 (§35)</div><div class=""kv"">" + s.MinHeadroomCm.ToString("F1", CultureInfo.InvariantCulture) + @" cm</div></div>
  <div class=""k""><div class=""kt"">BLOCKER / WARNING</div><div class=""kv"">" + s.BlockerCount + @" / " + s.WarningCount + @"</div></div>
</div>
<div class=""tabs"">
  <button class=""tb active"" data-t=""iss"">待修正清單 (" + res.Issues.Count + @")</button>
  <button class=""tb"" data-t=""run"">梯段幾何 (§33-34) (" + res.RunRows.Count + @")</button>
  <button class=""tb"" data-t=""hr"">3D 淨高 (§35) (" + res.HeadroomRows.Count + @")</button>
  <button class=""tb"" data-t=""vw"">詳圖標註檢核 (" + res.ViewRows.Count + @")</button>
</div>
<div id=""p-iss"" class=""pane active""><table><thead><tr><th>規則碼</th><th>等級</th><th>法規</th><th>所在空間</th><th>元件名稱</th><th>實測 / 基準</th><th>說明</th><th>建議</th></tr></thead><tbody id=""tbIss""></tbody></table></div>
<div id=""p-run"" class=""pane""><table><thead><tr><th>樓梯</th><th>屬性</th><th class=""num"">實寬(cm)</th><th class=""num"">級高R(cm)</th><th class=""num"">級深T(cm)</th><th class=""num"">2R+T</th><th>公式</th><th>所在空間</th><th>判定</th></tr></thead><tbody id=""tbRun""></tbody></table></div>
<div id=""p-hr"" class=""pane""><table><thead><tr><th>樓梯</th><th>測點</th><th class=""num"">淨測(cm)</th><th class=""num"">扣裝修(cm)</th><th class=""num"">淨高(cm)</th><th>撞擊元件</th><th>所在空間</th><th>判定</th></tr></thead><tbody id=""tbHr""></tbody></table></div>
<div id=""p-vw"" class=""pane""><table><thead><tr><th>視圖名稱</th><th>類型</th><th>圖號</th><th class=""num"">比例</th><th>樣板</th><th>缺漏標註</th><th>判定</th></tr></thead><tbody id=""tbVw""></tbody></table></div>
<script id=""d"" type=""application/json"">" + embedded + @"</script>
<script>
const D=JSON.parse(document.getElementById('d').textContent);
const esc=v=>String(v??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/""/g,'&quot;');
const pill=s=>'<span class=""pill '+(s==='BLOCKER'?'pill-b':(s==='WARNING'?'pill-w':(s==='INFO'?'pill-i':'pill-p')))+'"">'+esc(s)+'</span>';
document.querySelectorAll('.tb').forEach(b=>b.onclick=()=>{document.querySelectorAll('.tb').forEach(x=>x.classList.remove('active'));document.querySelectorAll('.pane').forEach(x=>x.classList.remove('active'));b.classList.add('active');document.getElementById('p-'+b.dataset.t).classList.add('active');});
document.getElementById('tbIss').innerHTML=(D.issues||[]).map(i=>'<tr><td>'+esc(i.code)+'</td><td>'+pill(i.severity)+'</td><td>'+esc(i.codeArticle)+'</td><td>'+esc(i.spaceLocation)+'</td><td>'+esc(i.elementName)+'</td><td>'+esc(i.measuredValue)+' / '+esc(i.limitValue)+'</td><td>'+esc(i.message)+'</td><td>'+esc(i.suggestion)+'</td></tr>').join('');
document.getElementById('tbRun').innerHTML=(D.runRows||[]).map(r=>'<tr><td>'+esc(r.stairLabel)+'</td><td>'+esc(r.kind)+'</td><td class=""num"">'+r.actualWidthCm.toFixed(1)+'</td><td class=""num"">'+r.riserCm.toFixed(2)+'</td><td class=""num"">'+r.treadCm.toFixed(2)+'</td><td class=""num"">'+r.comfort2RPlusTCm.toFixed(1)+'</td><td>'+esc(r.formulaText)+'</td><td>'+esc(r.spaceLocation)+'</td><td>'+pill(r.status)+'</td></tr>').join('');
document.getElementById('tbHr').innerHTML=(D.headroomRows||[]).map(h=>'<tr><td>'+esc(h.stairLabel)+'</td><td>'+esc(h.locationLabel)+'</td><td class=""num"">'+h.measuredClearCm.toFixed(1)+'</td><td class=""num"">'+h.finishAllowanceCm.toFixed(1)+'</td><td class=""num"">'+h.netClearCm.toFixed(1)+'</td><td>'+esc(h.hitTarget)+'</td><td>'+esc(h.spaceLocation)+'</td><td>'+pill(h.status)+'</td></tr>').join('');
document.getElementById('tbVw').innerHTML=(D.viewRows||[]).map(v=>'<tr><td>'+esc(v.viewName)+'</td><td>'+esc(v.viewKind)+'</td><td>'+esc(v.sheetNumber)+'</td><td class=""num"">1:'+v.scale+'</td><td>'+esc(v.templateName)+'</td><td>'+esc(v.missingItemsText)+'</td><td>'+pill(v.status)+'</td></tr>').join('');
</script></body></html>";
        }
    }
}
