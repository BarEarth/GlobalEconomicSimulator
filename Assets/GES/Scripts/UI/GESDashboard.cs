using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using GES.Core;
using GES.Data;
using GES.Diagnostics;
using GES.Integrated;

namespace GES.UI
{
    /// <summary>Lightweight runtime dashboard. Uses Unity IMGUI to avoid extra UI package dependencies.</summary>
    public sealed class GESDashboard : MonoBehaviour
    {
        private const string ProgramVersion = "v2.3.0";

        private GESBootstrap bootstrap;
        private int selectedCountry = 0;
        private int selectedChartMetric = 0;
        private bool showIndustryChart;
        private int selectedIndustry;
        private int selectedIndustryMetric;
        private Vector2 countryScroll;
        private GUIStyle titleStyle, sectionStyle, bodyStyle, mutedStyle, valueStyle, buttonStyle, smallStyle, versionStyle;
        private Texture2D pixel;
        private bool stylesReady;
        private bool logPanelOpen;
        private bool stagePanelOpen;
        private Vector2 stageScroll;
        private int logFilter;
        private Vector2 logScroll;
        private GUIStyle logTextStyle;

        public void Initialize(GESBootstrap owner) { bootstrap = owner; }

        private void EnsureStyles()
        {
            if (stylesReady) return;
            pixel = new Texture2D(1, 1); pixel.SetPixel(0, 0, Color.white); pixel.Apply();
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 25, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.92f,0.95f,1f) } };
            sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.86f,0.9f,0.97f) } };
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(0.78f,0.82f,0.9f) } };
            mutedStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, normal = { textColor = new Color(0.53f,0.59f,0.69f) } };
            valueStyle = new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, fontStyle = FontStyle.Bold, fixedHeight = 29 };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, normal = { textColor = new Color(0.8f,0.85f,0.93f) } };
            versionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.66f,0.82f,0.96f) }
            };
            logTextStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true, normal = { textColor = new Color(0.82f,0.87f,0.94f) } };
            stylesReady = true;
        }

        private void OnGUI()
        {
            if (bootstrap == null || bootstrap.CurrentWorld == null) return;
            EnsureStyles();
            float sx = Screen.width / 1440f;
            float sy = Screen.height / 900f;
            float scale = Mathf.Clamp(Mathf.Min(sx, sy), 0.68f, 1.35f);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            DrawRect(new Rect(0,0,w,h), new Color(0.035f,0.052f,0.078f));
            DrawHeader(w);
            float margin = 24, top = 88, gap = 14;
            float cardW = (w - margin*2 - gap*3) / 4f;
            CountryState selected = GetSelected();
            DrawKpi(new Rect(margin,top,cardW,104), "WORLD REAL GDP", FormatTrillion(WorldTotalGdp()), "10개 주요국 합계 · 십억 달러 기준");
            DrawKpi(new Rect(margin+(cardW+gap),top,cardW,104), "SELECTED COUNTRY", selected.countryName, selected.countryId + " · " + selected.currency);
            DrawKpi(new Rect(margin+2*(cardW+gap),top,cardW,104), "MONTHLY REAL GDP GROWTH", GetMonthlyGrowthPct(selected.countryId).ToString("+0.00;-0.00")+"%", "직전 월 대비 · 월간 성장률 연율 환산: "+selected.gdpGrowthAnnualPct.ToString("+0.00;-0.00")+"%");
            DrawKpi(new Rect(margin+3*(cardW+gap),top,cardW,104), "INFLATION / POLICY", selected.inflationAnnualPct.ToString("0.00")+"% / "+selected.policyRateAnnualPct.ToString("0.00")+"%", "연간 물가상승률 / 정책금리");

            float contentY = top + 118;
            float leftW = w*0.61f - margin;
            float rightX = margin + leftW + gap;
            float rightW = w - rightX - margin;
            float chartH = Mathf.Max(220, h*0.38f);
            DrawPanel(new Rect(margin,contentY,leftW,chartH), showIndustryChart ? "INDUSTRY COST & OUTPUT" : "ECONOMIC INDICATOR CHART",
                showIndustryChart ? "산업별 월간 생산·투입원가·가격·영업이익률" : "지표 선택 · 국가별 월간 시뮬레이션 이력");
            if (GUI.Button(new Rect(margin+leftW-184,contentY+8,82,25), "거시 지표", buttonStyle)) showIndustryChart = false;
            if (GUI.Button(new Rect(margin+leftW-96,contentY+8,82,25), "산업 원가", buttonStyle)) showIndustryChart = true;
            Rect chartRect = new Rect(margin+18,contentY+58,leftW-36,chartH-76);
            if (showIndustryChart) DrawIndustryChart(chartRect, selected.countryId);
            else DrawMetricChart(chartRect, selected.countryId);
            DrawPanel(new Rect(rightX,contentY,rightW,chartH), "COUNTRY SELECTOR", "국가를 선택하면 지표와 차트가 바뀝니다");
            DrawCountryList(new Rect(rightX+12,contentY+57,rightW-24,chartH-70));

            float lowerY = contentY + chartH + gap;
            float lowerH = h - lowerY - 18;
            DrawPanel(new Rect(margin,lowerY,w-margin*2,lowerH), "COUNTRY ECONOMIC SNAPSHOT", "현재 시뮬레이션 시점 · GDP 단위: 십억 달러");
            DrawCountryTable(new Rect(margin+18,lowerY+55,w-margin*2-36,lowerH-68));
            if (logPanelOpen) DrawLogPanel(w, h);
            if (stagePanelOpen) DrawStagePanel(w, h);
            GUI.matrix = old;
        }

        private void DrawHeader(float w)
        {
            DrawRect(new Rect(0,0,w,72), new Color(0.055f,0.078f,0.115f));
            GUI.Label(new Rect(24,13,600,34), "GLOBAL ECONOMIC SIMULATOR", titleStyle);

            // Compact version badge beside the main title; unobtrusive and visible at startup.
            Rect versionRect = new Rect(505,16,84,28);
            DrawRect(versionRect, new Color(0.10f,0.17f,0.25f));
            GUI.Label(versionRect, ProgramVersion, versionStyle);

            GUI.Label(new Rect(26,47,600,18), "WORLD ECONOMY  /  MACRO DASHBOARD  /  PROTOTYPE", mutedStyle);
            WorldState s = bootstrap.CurrentWorld;
            GUI.Label(new Rect(w-520,18,150,24), "SIMULATION  "+s.year+"-"+s.month.ToString("00"), sectionStyle);
            if (GUI.Button(new Rect(w-365,18,88,30), stagePanelOpen ? "200 STAGES ▲" : "200 STAGES", buttonStyle)) stagePanelOpen = !stagePanelOpen;
            if (GUI.Button(new Rect(w-272,18,70,30), logPanelOpen ? "LOG ▲" : "LOG ▼", buttonStyle)) logPanelOpen = !logPanelOpen;
            if (GUI.Button(new Rect(w-195,18,90,30), "+ 1 MONTH", buttonStyle)) bootstrap.AdvanceMonths(1);
            if (GUI.Button(new Rect(w-98,18,92,30), "+ 12 MONTHS", buttonStyle)) bootstrap.AdvanceMonths(12);
        }

        private void DrawStagePanel(float w, float h)
        {
            float panelW = Mathf.Min(760f, w - 36f);
            float panelH = Mathf.Min(620f, h - 110f);
            Rect panel = new Rect((w-panelW)*0.5f, (h-panelH)*0.5f, panelW, panelH);
            DrawRect(panel, new Color(0.025f,0.037f,0.056f,0.99f));
            GUI.Label(new Rect(panel.x+16,panel.y+10,panelW-32,24),
                "200-STAGE MODEL MONITOR  /  " + GetSelected().countryName, sectionStyle);
            GUI.Label(new Rect(panel.x+16,panel.y+36,panelW-32,20),
                "200개 계산 지표 · 현재 시뮬레이션 시점 · 일부 지표는 프로토타입 대리변수", mutedStyle);
            if (GUI.Button(new Rect(panel.x+panelW-190,panel.y+8,88,26),"전체 복사",buttonStyle))
                CopyStageMetrics();
            if (GUI.Button(new Rect(panel.x+panelW-92,panel.y+8,76,26),"닫기",buttonStyle)) stagePanelOpen=false;
            GESStageMetric[] metrics = bootstrap.IntegratedState == null ? null : bootstrap.IntegratedState.stageMetrics;
            List<GESStageDefinition> definitions = GESStageCatalog.All();
            string countryId = GetSelected().countryId;
            float viewY=panel.y+64, viewH=panelH-78;
            Rect view=new Rect(panel.x+12,viewY,panelW-24,viewH);
            float rowH=24f;
            stageScroll=GUI.BeginScrollView(view,stageScroll,new Rect(0,0,view.width-18,definitions.Count*rowH));
            for(int i=0;i<definitions.Count;i++)
            {
                GESStageDefinition def=definitions[i];
                GESStageMetric metric=null;
                if(metrics!=null) for(int j=0;j<metrics.Length;j++)
                    if(metrics[j].countryId==countryId && metrics[j].stageId==def.id) { metric=metrics[j]; break; }
                float y=i*rowH;
                if(i%2==0) DrawRect(new Rect(0,y,view.width-20,rowH),new Color(0.10f,0.13f,0.18f,0.65f));
                GUI.Label(new Rect(8,y+3,42,rowH-4),def.id.ToString("000"),smallStyle);
                GUI.Label(new Rect(52,y+3,180,rowH-4),def.domain,smallStyle);
                GUI.Label(new Rect(235,y+3,280,rowH-4),def.name,smallStyle);
                string value=metric==null ? "대기" : metric.value.ToString("N3")+" "+metric.unit;
                GUI.Label(new Rect(520,y+3,view.width-540,rowH-4),value,smallStyle);
            }
            GUI.EndScrollView();
        }

        private void CopyStageMetrics()
        {
            GESStageMetric[] metrics = bootstrap.IntegratedState == null ? null : bootstrap.IntegratedState.stageMetrics;
            if (metrics == null || metrics.Length == 0)
            {
                GUIUtility.systemCopyBuffer = "GES 200 STAGES\\n현재 복사할 계산 지표가 없습니다.";
                return;
            }

            string countryId = GetSelected().countryId;
            StringBuilder sb = new StringBuilder(24000);
            sb.AppendLine("GLOBAL ECONOMIC SIMULATOR - 200 STAGES");
            sb.AppendLine("Country: " + GetSelected().countryName + " (" + countryId + ")");
            sb.AppendLine("Period: " + bootstrap.CurrentWorld.year + "-" + bootstrap.CurrentWorld.month.ToString("00"));
            sb.AppendLine("Stage\\tDomain\\tName\\tValue\\tUnit");
            int copied = 0;
            for (int i = 0; i < metrics.Length; i++)
            {
                GESStageMetric m = metrics[i];
                if (m == null || m.countryId != countryId) continue;
                sb.Append(m.stageId.ToString("000")).Append('\t')
                  .Append(m.domain).Append('\t')
                  .Append(m.name).Append('\t')
                  .Append(m.value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)).Append('\t')
                  .AppendLine(m.unit);
                copied++;
            }
            GUIUtility.systemCopyBuffer = sb.ToString();
            GESRuntimeLog.Info("100Stage", "선택 국가의 200단계 지표 " + copied + "개를 클립보드에 복사했습니다.",
                bootstrap.CurrentWorld.year + "-" + bootstrap.CurrentWorld.month.ToString("00"), copied);
        }

        private void DrawLogPanel(float w, float h)
        {
            float panelH = Mathf.Min(270f, h * 0.42f);
            Rect panel = new Rect(18, h - panelH - 16, w - 36, panelH);
            DrawRect(panel, new Color(0.025f,0.037f,0.056f,0.98f));
            GUI.Label(new Rect(panel.x+14,panel.y+9,220,22), "GES SYSTEM LOG", sectionStyle);
            GESLogEntry[] all = GESRuntimeLog.Snapshot();
            int info=0, warning=0, error=0;
            for(int i=0;i<all.Length;i++) { if(all[i].level==GESLogLevel.Error) error++; else if(all[i].level==GESLogLevel.Warning) warning++; else info++; }
            GUI.Label(new Rect(panel.x+220,panel.y+11,420,20),
                "전체 "+all.Length+"   정보 "+info+"   경고 "+warning+"   오류 "+error, smallStyle);
            if (GUI.Button(new Rect(panel.x+panel.width-370,panel.y+7,82,25),"전체",buttonStyle)) logFilter=0;
            if (GUI.Button(new Rect(panel.x+panel.width-284,panel.y+7,82,25),"경고",buttonStyle)) logFilter=1;
            if (GUI.Button(new Rect(panel.x+panel.width-198,panel.y+7,82,25),"오류",buttonStyle)) logFilter=2;
            if (GUI.Button(new Rect(panel.x+panel.width-108,panel.y+7,94,25),"전체 복사",buttonStyle)) GUIUtility.systemCopyBuffer=FormatLog(all,false);
            if (GUI.Button(new Rect(panel.x+panel.width-108,panel.y+36,94,23),"오류 복사",buttonStyle)) GUIUtility.systemCopyBuffer=FormatLog(all,true);
            DrawRect(new Rect(panel.x+12,panel.y+37,panel.width-136,1),new Color(0.17f,0.21f,0.29f));
            StringBuilder text = new StringBuilder();
            int shown=0;
            for(int i=all.Length-1;i>=0;i--)
            {
                GESLogEntry e=all[i];
                if(logFilter==1 && e.level!=GESLogLevel.Warning) continue;
                if(logFilter==2 && e.level!=GESLogLevel.Error) continue;
                text.Append(e.timestamp).Append(" [").Append(e.level.ToString().ToUpperInvariant()).Append("] [").Append(e.source).Append("] ");
                if(e.stage>0) text.Append("Stage ").Append(e.stage).Append(" ");
                if(!string.IsNullOrEmpty(e.period)) text.Append(e.period).Append(" ");
                text.AppendLine(e.message);
                if(!string.IsNullOrEmpty(e.stackTrace)) text.AppendLine(e.stackTrace);
                shown++;
                if(shown>=180) break;
            }
            Rect view=new Rect(panel.x+12,panel.y+64,panel.width-136,panel.height-76);
            float contentH=Mathf.Max(view.height,shown*31f);
            logScroll=GUI.BeginScrollView(view,logScroll,new Rect(0,0,view.width-18,contentH));
            GUI.Label(new Rect(0,0,view.width-28,contentH),text.ToString(),logTextStyle);
            GUI.EndScrollView();
        }

        private string FormatLog(GESLogEntry[] all, bool errorsOnly)
        {
            StringBuilder sb=new StringBuilder();
            sb.AppendLine("GLOBAL ECONOMIC SIMULATOR - DIAGNOSTIC LOG");
            sb.AppendLine("Version: "+ProgramVersion+" | Entries: "+all.Length);
            for(int i=0;i<all.Length;i++)
            {
                GESLogEntry e=all[i];
                if(errorsOnly && e.level!=GESLogLevel.Error) continue;
                sb.Append(e.timestamp).Append(" [").Append(e.level.ToString().ToUpperInvariant())
                  .Append("] [").Append(e.source).Append("] ");
                if(e.stage>0) sb.Append("Stage ").Append(e.stage).Append(" ");
                if(!string.IsNullOrEmpty(e.period)) sb.Append(e.period).Append(" ");
                sb.AppendLine(e.message);
                if(!string.IsNullOrEmpty(e.stackTrace)) sb.AppendLine(e.stackTrace);
            }
            return sb.ToString();
        }

        private void DrawKpi(Rect r, string label, string value, string foot)
        {
            DrawRect(r,new Color(0.075f,0.103f,0.15f));
            GUI.Label(new Rect(r.x+14,r.y+10,r.width-24,18),label,mutedStyle);
            GUI.Label(new Rect(r.x+14,r.y+32,r.width-24,31),value,valueStyle);
            GUI.Label(new Rect(r.x+14,r.y+73,r.width-24,18),foot,smallStyle);
        }

        private void DrawPanel(Rect r, string title, string subtitle)
        {
            DrawRect(r,new Color(0.065f,0.088f,0.13f));
            GUI.Label(new Rect(r.x+16,r.y+12,r.width-32,22),title,sectionStyle);
            GUI.Label(new Rect(r.x+16,r.y+34,r.width-32,17),subtitle,mutedStyle);
            DrawRect(new Rect(r.x+14,r.y+54,r.width-28,1),new Color(0.17f,0.21f,0.29f));
        }

        private void DrawCountryList(Rect r)
        {
            CountryState[] countries=bootstrap.CurrentWorld.countries;
            float rowH=29;
            countryScroll=GUI.BeginScrollView(r,countryScroll,new Rect(0,0,r.width-16,countries.Length*rowH));
            for(int i=0;i<countries.Length;i++)
            {
                CountryState c=countries[i]; Rect row=new Rect(0,i*rowH,r.width-18,rowH-2);
                if(i==selectedCountry) DrawRect(row,new Color(0.12f,0.22f,0.34f));
                if(GUI.Button(row,GUIContent.none,GUIStyle.none)) selectedCountry=i;
                GUI.Label(new Rect(row.x+5,row.y+5,row.width-10,20),c.countryId+"   "+c.countryName,smallStyle);
                GUI.Label(new Rect(row.x+row.width-105,row.y+5,100,20),c.realGdpBillion.ToString("N0")+" B",smallStyle);
            }
            GUI.EndScrollView();
        }

        private static readonly string[] ChartMetricNames = {
            "실질 GDP", "명목 GDP", "물가상승률", "정책금리", "실업률", "환율지수",
            "순수출", "생산성", "소비", "투자", "정부지출", "신뢰지수"
        };
        private static readonly string[] ChartMetricUnits = {
            "십억 USD", "십억 USD", "%", "%", "%", "지수",
            "십억 USD", "지수", "십억 USD", "십억 USD", "십억 USD", "지수"
        };

        private void DrawMetricChart(Rect r,string countryId)
        {
            GUI.BeginGroup(r);
            Rect local = new Rect(0, 0, r.width, r.height);
            DrawRect(local,new Color(0.045f,0.064f,0.096f));

            // Twelve selectable macroeconomic series; each point comes from a saved monthly WorldState snapshot.
            float gap = 4f;
            float buttonW = (local.width - 10f * gap) / 6f;
            for (int i = 0; i < ChartMetricNames.Length; i++)
            {
                int row = i / 6, col = i % 6;
                Rect br = new Rect(5f + col * (buttonW + gap), 4f + row * 25f, buttonW, 22f);
                Color old = GUI.color;
                if (selectedChartMetric == i) GUI.color = new Color(0.28f, 0.55f, 0.76f);
                if (GUI.Button(br, ChartMetricNames[i], buttonStyle)) selectedChartMetric = i;
                GUI.color = old;
            }

            IList<WorldState> history=bootstrap.History;
            float plotTop = 60f;
            if(history.Count<2)
            {
                GUI.Label(new Rect(8,plotTop,local.width-16,20),"시계열 데이터가 충분하지 않습니다. 월 진행 후 데이터가 누적됩니다.",bodyStyle);
                GUI.EndGroup(); return;
            }
            List<float> values=new List<float>();
            List<string> periods=new List<string>();
            for(int i=0;i<history.Count;i++)
            {
                CountryState c=Find(history[i],countryId);
                if(c!=null) { values.Add((float)GetChartMetric(c,selectedChartMetric)); periods.Add(c.year+"-"+c.month.ToString("00")); }
            }
            if(values.Count<2) { GUI.EndGroup(); return; }
            float min=values[0],max=values[0];
            foreach(float v in values){min=Mathf.Min(min,v);max=Mathf.Max(max,v);}
            float padding = Mathf.Max(Mathf.Abs(max-min)*0.12f, Mathf.Max(Mathf.Abs(max)*0.002f, 0.01f));
            min -= padding; max += padding;
            float range=Mathf.Max(max-min,0.01f);
            float plotLeft=58f, plotRight=local.width-12f, plotBottom=local.height-24f;
            float plotWidth=Mathf.Max(1f,plotRight-plotLeft), plotHeight=Mathf.Max(1f,plotBottom-plotTop);
            for(int g=0;g<=4;g++)
            {
                float y=plotTop+plotHeight*g/4f;
                DrawRect(new Rect(plotLeft,y,plotWidth,1),new Color(0.16f,0.2f,0.27f));
                float labelValue=max-(max-min)*g/4f;
                GUI.Label(new Rect(2,y-7,53,15),labelValue.ToString("0.##"),mutedStyle);
            }
            Vector2 prev=Vector2.zero;
            for(int i=0;i<values.Count;i++)
            {
                float x=plotLeft+plotWidth*i/(values.Count-1f);
                float normalized=Mathf.Clamp01((values[i]-min)/range);
                float y=plotBottom-normalized*plotHeight;
                Vector2 cur=new Vector2(x,y);
                if(i>0) DrawClippedLine(prev,cur,plotLeft,plotTop,plotRight,plotBottom,2f,new Color(0.24f,0.72f,0.93f));
                prev=cur;
            }
            GUI.Label(new Rect(plotLeft,local.height-18,150,15),periods[0],mutedStyle);
            GUI.Label(new Rect(local.width-160,local.height-18,150,15),periods[periods.Count-1]+"  ·  "+ChartMetricUnits[selectedChartMetric],mutedStyle);
            GUI.EndGroup();
        }

        private static double GetChartMetric(CountryState c, int metric)
        {
            switch(metric)
            {
                case 0: return c.realGdpBillion;
                case 1: return c.nominalGdpBillion;
                case 2: return c.inflationAnnualPct;
                case 3: return c.policyRateAnnualPct;
                case 4: return c.unemploymentPct;
                case 5: return c.exchangeRateIndex;
                case 6: return c.netExportsBillion;
                case 7: return c.productivityIndex;
                case 8: return c.consumptionBillion;
                case 9: return c.investmentBillion;
                case 10: return c.governmentSpendingBillion;
                case 11: return c.confidenceIndex;
                default: return c.realGdpBillion;
            }
        }

        private static readonly string[] IndustryNames = {
            "Agriculture", "Energy", "Mining", "Manufacturing", "Construction", "Transport", "Services", "Technology"
        };
        private static readonly string[] IndustryMetricNames = { "생산량", "단위원가", "제품가격", "영업이익률" };
        private static readonly string[] IndustryMetricUnits = { "십억 USD", "지수", "지수", "%" };

        private void DrawIndustryChart(Rect r, string countryId)
        {
            GUI.BeginGroup(r);
            Rect local = new Rect(0, 0, r.width, r.height);
            DrawRect(local, new Color(0.045f,0.064f,0.096f));
            float gap = 3f;
            float industryButtonW = (local.width - 10f - 7f * gap) / 8f;
            for (int i = 0; i < IndustryNames.Length; i++)
            {
                Rect br = new Rect(5f + i * (industryButtonW + gap), 3f, industryButtonW, 23f);
                Color old = GUI.color;
                if (selectedIndustry == i) GUI.color = new Color(0.28f, 0.55f, 0.76f);
                if (GUI.Button(br, IndustryNames[i], buttonStyle)) selectedIndustry = i;
                GUI.color = old;
            }
            float metricW = (local.width - 10f - 3f * gap) / 4f;
            for (int i = 0; i < IndustryMetricNames.Length; i++)
            {
                Rect br = new Rect(5f + i * (metricW + gap), 29f, metricW, 23f);
                Color old = GUI.color;
                if (selectedIndustryMetric == i) GUI.color = new Color(0.28f, 0.55f, 0.76f);
                if (GUI.Button(br, IndustryMetricNames[i], buttonStyle)) selectedIndustryMetric = i;
                GUI.color = old;
            }

            IntegratedMonthSnapshot[] history = bootstrap.IntegratedState == null ? null : bootstrap.IntegratedState.history;
            float plotTop = 60f;
            if (history == null || history.Length < 2)
            {
                GUI.Label(new Rect(8,plotTop,local.width-16,34),"산업 월별 기록이 두 달 이상 쌓이면 추세를 표시합니다.",bodyStyle);
                GUI.EndGroup(); return;
            }
            var values = new List<float>(); var periods = new List<string>();
            string industryId = IndustryNames[Mathf.Clamp(selectedIndustry,0,IndustryNames.Length-1)];
            foreach (IntegratedMonthSnapshot snapshot in history)
            {
                IndustryAccount account = FindIndustry(snapshot, countryId, industryId);
                if (account == null) continue;
                values.Add((float)GetIndustryMetric(account, selectedIndustryMetric));
                periods.Add(snapshot.year+"-"+snapshot.month.ToString("00"));
            }
            if (values.Count < 2) { GUI.EndGroup(); return; }

            float min=values[0], max=values[0];
            foreach(float value in values){min=Mathf.Min(min,value);max=Mathf.Max(max,value);}
            float padding=Mathf.Max(Mathf.Abs(max-min)*.12f,Mathf.Max(Mathf.Abs(max)*.002f,.01f));
            min-=padding; max+=padding;
            float range=Mathf.Max(max-min,.01f), plotLeft=58f, plotRight=local.width-12f, plotBottom=local.height-24f;
            float plotWidth=Mathf.Max(1f,plotRight-plotLeft), plotHeight=Mathf.Max(1f,plotBottom-plotTop);
            for(int g=0;g<=4;g++)
            {
                float y=plotTop+plotHeight*g/4f;
                DrawRect(new Rect(plotLeft,y,plotWidth,1),new Color(.16f,.2f,.27f));
                GUI.Label(new Rect(2,y-7,53,15), (max-(max-min)*g/4f).ToString("0.##"),mutedStyle);
            }
            Vector2 previous=Vector2.zero;
            for(int i=0;i<values.Count;i++)
            {
                float x=plotLeft+plotWidth*i/(values.Count-1f);
                float normalized=Mathf.Clamp01((values[i]-min)/range);
                Vector2 current=new Vector2(x,plotBottom-normalized*plotHeight);
                if(i>0) DrawClippedLine(previous,current,plotLeft,plotTop,plotRight,plotBottom,2f,new Color(.35f,.82f,.55f));
                previous=current;
            }
            GUI.Label(new Rect(plotLeft,local.height-18,150,15),periods[0],mutedStyle);
            GUI.Label(new Rect(local.width-160,local.height-18,150,15),periods[periods.Count-1]+" · "+IndustryMetricUnits[selectedIndustryMetric],mutedStyle);
            GUI.EndGroup();
        }

        private static IndustryAccount FindIndustry(IntegratedMonthSnapshot snapshot, string countryId, string industryId)
        {
            if (snapshot == null || snapshot.industries == null) return null;
            foreach (IndustryAccount account in snapshot.industries)
                if (account != null && account.countryId == countryId && account.industryId == industryId) return account;
            return null;
        }

        private static double GetIndustryMetric(IndustryAccount account, int metric)
        {
            switch (metric)
            {
                case 0: return account.output;
                case 1: return account.unitCostIndex;
                case 2: return account.outputPriceIndex;
                case 3: return account.operatingMargin * 100.0;
                default: return account.output;
            }
        }

        private float GetMonthlyGrowthPct(string countryId)
        {
            IList<WorldState> history=bootstrap.History;
            if(history.Count<2) return 0f;
            CountryState previous=Find(history[history.Count-2],countryId);
            CountryState current=Find(history[history.Count-1],countryId);
            if(previous==null || current==null || previous.realGdpBillion<=0) return 0f;
            return (float)((current.realGdpBillion/previous.realGdpBillion-1.0)*100.0);
        }

        private void DrawCountryTable(Rect r)
        {
            CountryState[] cs=bootstrap.CurrentWorld.countries;
            float[] widths={0.10f,0.27f,0.16f,0.15f,0.15f,0.17f};
            string[] headers={"ID","COUNTRY","REAL GDP","MONTHLY","INFLATION","POLICY RATE"};
            float x=r.x;
            for(int j=0;j<headers.Length;j++){float cw=r.width*widths[j];GUI.Label(new Rect(x,r.y,cw,18),headers[j],mutedStyle);x+=cw;}
            for(int i=0;i<cs.Length;i++)
            {
                CountryState c=cs[i];float y=r.y+22+i*23;x=r.x;
                string[] vals={c.countryId,c.countryName,c.realGdpBillion.ToString("N0"),GetMonthlyGrowthPct(c.countryId).ToString("+0.00;-0.00")+"%",c.inflationAnnualPct.ToString("0.00")+"%",c.policyRateAnnualPct.ToString("0.00")+"%"};
                for(int j=0;j<vals.Length;j++){float cw=r.width*widths[j];GUI.Label(new Rect(x,y,cw,19),vals[j],smallStyle);x+=cw;}
            }
        }

        private CountryState GetSelected(){CountryState[] c=bootstrap.CurrentWorld.countries;selectedCountry=Mathf.Clamp(selectedCountry,0,c.Length-1);return c[selectedCountry];}
        private static CountryState Find(WorldState s,string id){foreach(CountryState c in s.countries)if(c.countryId==id)return c;return null;}
        private double WorldTotalGdp(){double total=0;foreach(CountryState c in bootstrap.CurrentWorld.countries)total+=c.realGdpBillion;return total;}
        private static string FormatTrillion(double billion){return (billion/1000.0).ToString("N2")+" T USD";}
        private void DrawRect(Rect r,Color c){Color old=GUI.color;GUI.color=c;GUI.DrawTexture(r,pixel);GUI.color=old;}
        // Draw the series as clipped pixel stamps instead of rotated GUI textures.
        // RotateAroundPivot can escape the IMGUI group clip on some Unity layouts.
        private void DrawClippedLine(Vector2 a, Vector2 b, float clipLeft, float clipTop,
            float clipRight, float clipBottom, float width, Color color)
        {
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy))));
            float half = width * 0.5f;
            Color old = GUI.color;
            GUI.color = color;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = a.x + dx * t;
                float y = a.y + dy * t;
                // Reject stamps outside the plot rectangle, and trim stamps at its edges.
                if (x < clipLeft - half || x > clipRight + half || y < clipTop - half || y > clipBottom + half)
                    continue;
                float left = Mathf.Max(clipLeft, x - half);
                float top = Mathf.Max(clipTop, y - half);
                float right = Mathf.Min(clipRight, x + half);
                float bottom = Mathf.Min(clipBottom, y + half);
                if (right > left && bottom > top)
                    GUI.DrawTexture(new Rect(left, top, right - left, bottom - top), pixel);
            }
            GUI.color = old;
        }
    }
}

