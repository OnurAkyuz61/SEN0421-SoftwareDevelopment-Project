const fs = require("fs");
const {
  Document, Packer, Paragraph, TextRun, ImageRun, Table, TableRow, TableCell, WidthType, ShadingType,
  AlignmentType, HeadingLevel, BorderStyle, LevelFormat, PageBreak, TableOfContents, Header, Footer,
  PageNumber, TabStopType, VerticalAlign, LineRuleType,
} = require("docx");

const dims = JSON.parse(fs.readFileSync("dims.json", "utf8"));
const FONT = "Times New Roman";
const TEAL = "0F766E", INK = "0F1C24", MUTED = "4B5A60", RULE = "B8C4C0", HEAD_BG = "E3EFEC", ALT_BG = "F6F8F7";
const CONTENT_W = 9638; // A4 with 2.0 cm side margins (11906 - 2*1134)

// ---------- helpers ----------
let figNo = 0, tabNo = 0;
const runs = (text, base = {}) => {
  // **bold** and `code` inline markup
  const out = [];
  const re = /(\*\*[^*]+\*\*|`[^`]+`)/g;
  let last = 0, m;
  while ((m = re.exec(text))) {
    if (m.index > last) out.push(new TextRun({ text: text.slice(last, m.index), ...base }));
    const t = m[0];
    if (t.startsWith("**")) out.push(new TextRun({ ...base, text: t.slice(2, -2), bold: true }));
    else out.push(new TextRun({ ...base, text: t.slice(1, -1), font: "Courier New", size: base.size ? base.size - 1 : 21, color: "1F4F4A" }));
    last = m.index + t.length;
  }
  if (last < text.length) out.push(new TextRun({ text: text.slice(last), ...base }));
  return out;
};
const P = (text, opts = {}) => new Paragraph({ children: runs(text), alignment: AlignmentType.JUSTIFIED, ...opts });
const H1 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_1, children: [new TextRun(t)], pageBreakBefore: true });
const H1n = (t) => new Paragraph({ heading: HeadingLevel.HEADING_1, children: [new TextRun(t)] });
const H2 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_2, children: [new TextRun(t)] });
const H3 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_3, children: [new TextRun(t)] });
const B = (text, level = 0) => new Paragraph({ children: runs(text), numbering: { reference: "bul", level }, alignment: AlignmentType.LEFT });
const N = (text, ref = "num") => new Paragraph({ children: runs(text), numbering: { reference: ref, level: 0 } });
const bullets = (arr) => arr.map((t) => B(t));

function cell(text, w, { head = false, shade, bold = false, align = AlignmentType.LEFT, keepNext = false } = {}) {
  return new TableCell({
    width: { size: w, type: WidthType.DXA },
    shading: head ? { fill: HEAD_BG, type: ShadingType.CLEAR, color: "auto" } : shade ? { fill: shade, type: ShadingType.CLEAR, color: "auto" } : undefined,
    margins: { top: 50, bottom: 50, left: 90, right: 90 },
    verticalAlign: VerticalAlign.CENTER,
    children: String(text).split("\n").map((line) => new Paragraph({
      alignment: align, spacing: { before: 0, after: 0, line: 252 }, keepNext,
      children: runs(line, { size: 20, bold: head || bold || undefined, color: head ? INK : undefined }),
    })),
  });
}
function table(headers, rows, widths, caption) {
  const total = widths.reduce((a, b) => a + b, 0);
  const border = { style: BorderStyle.SINGLE, size: 4, color: RULE };
  const out = [];
  out.push(new Table({
    width: { size: total, type: WidthType.DXA },
    columnWidths: widths,
    borders: { top: border, bottom: border, left: border, right: border, insideHorizontal: border, insideVertical: border },
    rows: [
      new TableRow({ tableHeader: true, children: headers.map((h, i) => cell(h, widths[i], { head: true })) }),
      ...rows.map((r, ri) => new TableRow({ cantSplit: true, children: r.map((c, i) => cell(c, widths[i], { shade: ri % 2 ? ALT_BG : undefined, keepNext: !!caption && ri === rows.length - 1 })) })),
    ],
  }));
  if (caption) {
    tabNo++;
    out.push(new Paragraph({ style: "Caption", alignment: AlignmentType.CENTER, spacing: { before: 100, after: 240 },
      children: [new TextRun({ text: `Table ${tabNo}. `, bold: true }), ...runs(caption)] }));
  } else out.push(new Paragraph({ spacing: { before: 0, after: 120 }, children: [] }));
  return out;
}
function figure(file, caption, { maxW = 6.3, maxH = 8.2 } = {}) {
  const [w, h] = dims[file];
  let wi = maxW, hi = (h / w) * wi;
  if (hi > maxH) { hi = maxH; wi = (w / h) * hi; }
  figNo++;
  const type = file.endsWith(".png") ? "png" : "jpg";
  return [
    new Paragraph({ alignment: AlignmentType.CENTER, keepNext: true, spacing: { before: 120, after: 60, line: 240, lineRule: LineRuleType.AUTO },
      children: [new ImageRun({ type, data: fs.readFileSync(file), transformation: { width: Math.round(wi * 96), height: Math.round(hi * 96) },
        altText: { title: caption, description: caption, name: file } })] }),
    new Paragraph({ style: "Caption", alignment: AlignmentType.CENTER, children: [new TextRun({ text: `Figure ${figNo}. `, bold: true }), new TextRun(caption)] }),
  ];
}
const note = (text) => new Paragraph({
  children: runs(text, { size: 21 }),
  shading: { fill: "F1F7F5", type: ShadingType.CLEAR, color: "auto" },
  border: { left: { style: BorderStyle.SINGLE, size: 18, color: TEAL, space: 8 } },
  spacing: { before: 120, after: 160 }, indent: { left: 140, right: 140 },
});

// ---------- cover ----------
const cover = [
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { before: 600, after: 60 }, children: [new TextRun({ text: "İSTANBUL KÜLTÜR UNIVERSITY", bold: true, size: 32, color: INK })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 40 }, children: [new TextRun({ text: "Faculty of Engineering", size: 26 })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 600 }, children: [new TextRun({ text: "SEN0421 – Software Development with Standards · 2026–2027 Fall Semester", size: 24 })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, border: { top: { style: BorderStyle.SINGLE, size: 12, color: TEAL, space: 14 } }, spacing: { before: 200, after: 120 }, children: [new TextRun({ text: "ServiceDesk", bold: true, size: 64, color: TEAL })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 120 }, children: [new TextRun({ text: "ISO 9001-Aligned IT Service Desk (SDS-07)", size: 34, color: INK })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: TEAL, space: 14 } }, spacing: { after: 600 }, children: [new TextRun({ text: "Test Results Report", italics: true, size: 30, color: MUTED })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 160 }, children: [new TextRun({ text: "Project Team", bold: true, size: 26 })] }),
];
const teamW = [1900, 3300, 1800];
const team = [
  ["2200005590", "Onur Akyüz", "Team Lead"],
  ["2100005226", "Emirhan Mollahüseyinoğlu", "Developer"],
  ["2300006496", "Rana Neslihan Kurt", "Developer"],
  ["2300007578", "Zeynep Avcı", "Developer"],
];
cover.push(new Table({
  width: { size: 7000, type: WidthType.DXA }, columnWidths: teamW, alignment: AlignmentType.CENTER,
  borders: { top: { style: BorderStyle.SINGLE, size: 4, color: RULE }, bottom: { style: BorderStyle.SINGLE, size: 4, color: RULE }, left: { style: BorderStyle.NONE, size: 0, color: "FFFFFF" }, right: { style: BorderStyle.NONE, size: 0, color: "FFFFFF" }, insideHorizontal: { style: BorderStyle.SINGLE, size: 4, color: RULE }, insideVertical: { style: BorderStyle.NONE, size: 0, color: "FFFFFF" } },
  rows: [new TableRow({ children: [cell("Student ID", teamW[0], { head: true }), cell("Name", teamW[1], { head: true }), cell("Role", teamW[2], { head: true })] }),
    ...team.map((r) => new TableRow({ children: [cell(r[0], teamW[0], { bold: r[2] === "Team Lead" }), cell(r[1], teamW[1], { bold: r[2] === "Team Lead" }), cell(r[2], teamW[2], { bold: r[2] === "Team Lead" })] }))],
}));
cover.push(
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { before: 700, after: 40 }, children: [new TextRun({ text: "Document version 1.0 · December 2026", size: 24 })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, children: [new TextRun({ text: "Repository: SEN0421-SoftwareDevelopment-Project (branch main)", size: 22, color: MUTED })] }),
);
// ---------- front matter ----------
const uatData = JSON.parse(fs.readFileSync("uat.json", "utf8")).uat;
const front = [
  new Paragraph({ children: [new PageBreak()] }),
  new Paragraph({ style: "TitleSmall", children: [new TextRun("Document Control")] }),
  ...table(["Item", "Value"], [
    ["Document", "ServiceDesk – Test Results Report"],
    ["Course", "SEN0421 – Software Development with Standards (2026–2027 Fall)"],
    ["Institution", "İstanbul Kültür University, Faculty of Engineering"],
    ["Project code", "SDS-07 – ISO 9001-aligned IT Service Desk"],
    ["Version / status", "1.0 – Final delivery"],
    ["Date", "3 December 2026"],
    ["Software under test", "Git branch `main`, ASP.NET Core 10 (net10.0), 37 EF Core migrations"],
    ["Standards followed", "IEEE 1012-2016 (verification and validation), IEEE 829 style test records, ISO 9001:2015"],
    ["Related documents", "`docs/technical-documentation/` (technical documentation), `docs/test/uat-acceptance-test.md`, `docs/test/manual-uat-run-macos.md`, `docs/standards/ieee-1012-vv-report.md`, `docs/qa/security-review.md`, `docs/reports/performance-report.md`"],
  ], [2600, 7038]),
  new Paragraph({ style: "TitleSmall", pageBreakBefore: true, children: [new TextRun("Revision History")] }),
  ...table(["Version", "Date", "Sprint", "Changes", "Approved by"], [
    ["0.1", "6 Nov 2026", "Sprint 2", "Test plan and environment; first unit tests for workflow, SLA calculation, approval policy and password rules; UAT scenario list started", "Onur Akyüz (Team Lead)"],
    ["0.2", "20 Nov 2026", "Sprint 3", "Integration tests with WebApplicationFactory; results for ISO modules (nonconformities, surveys, knowledge base), chatbot answer quality measurement", "Onur Akyüz (Team Lead)"],
    ["0.3", "30 Nov 2026", "Sprint 4", "QA week: security review (OWASP Top 10) and defect list, authorization and anti-forgery coverage scans, smoke tests", "Onur Akyüz (Team Lead)"],
    ["0.9", "2 Dec 2026", "Sprint 4", "UAT completed (96/96), performance measurement with 1000 requests, requirements coverage", "Onur Akyüz (Team Lead)"],
    ["1.0", "3 Dec 2026", "Sprint 4", "Final results: 1266 automated tests, manual UAT run on macOS, GitHub Actions CI results, conclusion and sign-off", "Onur Akyüz (Team Lead)"],
  ], [850, 1250, 950, 4888, 1700], "Revision history"),
  new Paragraph({ style: "TitleSmall", pageBreakBefore: true, children: [new TextRun("Table of Contents")] }),
  new TableOfContents("Table of Contents", { hyperlink: true, headingStyleRange: "1-2" }),
];

// ---------- body ----------
const body = [];
const add = (...xs) => xs.forEach((x) => (Array.isArray(x) ? body.push(...x) : body.push(x)));

// 1. Summary
add(H1("1. Executive Summary"),
  P("This report presents the verification and validation (V&V) results of **ServiceDesk**, the ISO 9001-aligned IT service desk developed for SEN0421. Testing covered automated unit and integration tests, continuous integration on GitHub Actions, role-based user acceptance testing (UAT), a manual run on the real application, a security review, performance measurements and a chatbot answer quality check."),
  ...table(["Test activity", "Scope", "Result"], [
    ["Automated tests (xUnit)", "872 test methods, 1266 executed test cases", "**1261 passed, 0 failed, 5 skipped** (opt-in performance tests)"],
    ["Continuous integration", "GitHub Actions: Windows / macOS build and test, SQL Server 2022 migrations, publish", "**All jobs passed**: Windows, macOS, SQL Server migrations and publish"],
    ["User acceptance test", "96 scenarios in 7 sections, 3 roles", "**96 passed, 0 failed** (77 on first run, 19 after a fix)"],
    ["Manual UAT on the real application", "24 scenarios, macOS + Docker SQL Server 2022", "**24 passed** (5 after a fix)"],
    ["Security review", "OWASP Top 10, headers, libraries", "4 findings: 3 fixed, 1 mitigated; no open high risk"],
    ["Performance", "20 screens, 1000-request data set", "Slowest screen 63.9 → 14.9–21.4 ms; total queries 230 → 201"],
    ["Chatbot answer quality", "15 questions against the knowledge base", "Accuracy 80%, precision 87.5%, recall 77.8%"],
    ["Defects", "All sources", "**37 found, 37 fixed or mitigated, 0 open**"],
  ], [2400, 3600, 3638], "Summary of test results"),
  note("**Conclusion:** all exit criteria in Section 3.3 are met. The application is verified against its functional and non-functional requirements and validated by acceptance testing; it is recommended for final delivery."),
);

// 2. Introduction
add(H1("2. Introduction"),
  H2("2.1 Purpose"),
  P("The purpose of this report is to document how ServiceDesk was tested, which results were obtained, which defects were found and how they were resolved, so that the course instructor can evaluate the quality of the delivered software. It follows the structure of an IEEE 1012 V&V report with IEEE 829 style test records."),
  H2("2.2 Test Items"),
  ...table(["Item", "Version / identifier"], [
    ["Web application", "`ServiceDesk/ServiceDesk` (ASP.NET Core 10 MVC, net10.0)"],
    ["Test project", "`ServiceDesk/ServiceDesk.Tests` (xUnit, 81 test files)"],
    ["Database schema", "37 EF Core migrations, SQL Server 2022 / LocalDB"],
    ["Pipeline", "`.github/workflows/ci.yml`"],
    ["Baseline", "Git branch `main`, 3 December 2026"],
  ], [2600, 7038], "Test items"),
  H2("2.3 Features Tested"),
  P("Sign-in with OTP and session rules; role-based authorization; request lifecycle; SLA calculation, monitoring and escalation; change approvals; catalog and organisation; user management and KVKK anonymization; ISO 9001 modules (nonconformities, surveys, knowledge base, KPI, management review); notifications and message queue; chatbot and search; reports and CSV export; uploads and retention; interface texts, dates, Turkish/English interface and themes; production readiness and performance."),
  H2("2.4 Features Not Tested"),
  ...bullets([
    "Real SMS / WhatsApp gateways, a real antivirus engine and a production LLM: they are simulated by design (out of scope, see the technical documentation, Section 1.2).",
    "Single sign-on / Active Directory and CMDB integration: not part of the project scope.",
    "Load and stress testing with many concurrent users: only single-user response times were measured (Section 9).",
  ]),
);

// 3. Approach
add(H1("3. Test Approach"),
  H2("3.1 Test Levels"),
  ...table(["Level", "Technique", "Tools", "Responsibility"], [
    ["Unit", "White-box tests of pure rule classes (workflow, SLA arithmetic, approval policy, password, upload and CSV rules)", "xUnit", "Developer of the module"],
    ["Integration", "Black-box HTTP tests through the real middleware pipeline and an in-memory SQLite database", "xUnit, `WebApplicationFactory`", "Developer of the module"],
    ["Coverage scans", "Reflection over all controllers / forms: every action has an authorization rule, every POST has an anti-forgery token", "xUnit", "Team lead"],
    ["System / CI", "Clean build, full test suite and migration chain on fresh runners", "GitHub Actions", "Team lead"],
    ["Acceptance (UAT)", "Scenario-based, role-based testing against expected results", "UAT table, automated UAT tests, manual run", "Whole team"],
    ["Non-functional", "Security review, performance measurement, chatbot quality, contrast and language checks", "OWASP checklist, perf harness, browser crawler", "Whole team"],
  ], [1500, 4000, 2300, 1838], "Test levels"),
  H2("3.2 Entry Criteria"),
  ...bullets([
    "The feature is merged into `main` and the solution builds without errors.",
    "The demo database can be created from the migration chain and seeded (`setup.sh` / `setup.bat`).",
    "Each UAT scenario has a precondition, steps and an expected result written before it is run.",
  ]),
  H2("3.3 Exit Criteria"),
  ...table(["Criterion", "Target", "Actual", "Met"], [
    ["Automated tests failing", "0", "0", "Yes"],
    ["UAT scenarios passed", "100%", "96 / 96 (100%)", "Yes"],
    ["Open high-severity defects", "0", "0", "Yes"],
    ["Open defects of any severity", "0 (or accepted with reason)", "0", "Yes"],
    ["Requirements with at least one passing test", "100%", "31 / 31 (100%)", "Yes"],
    ["CI pipeline", "Build, tests and migrations pass", "Passed (Windows, macOS, SQL Server)", "Yes"],
  ], [3700, 2200, 2638, 1100], "Exit criteria"),
  H2("3.4 Defect Severity Levels"),
  ...table(["Severity", "Definition"], [
    ["High", "Security or privacy impact, data loss, or a core function unusable"],
    ["Medium", "A function gives wrong results or fails in some conditions; a workaround exists"],
    ["Low", "Cosmetic, wording, usability or consistency problem"],
  ], [1600, 8038], "Severity levels"),
);

// 4. Environment
add(H1("4. Test Environment"),
  ...table(["Environment", "Operating system", "Runtime and database", "Used for"], [
    ["Developer machine", "macOS (Apple Silicon)", ".NET SDK 10.0.401, SQL Server 2022 in Docker", "Final automated run, manual UAT, performance measurement"],
    ["Developer machines", "Windows 10/11", ".NET 10, SQL Server LocalDB", "Development and local test runs (`qa-check.bat`)"],
    ["CI – build and test", "windows-latest, macos-latest (GitHub-hosted)", ".NET 10.0.x, SQLite in-memory", "Automated tests on every push"],
    ["CI – database", "ubuntu-latest", "SQL Server 2022 service container", "Migration chain on an empty database"],
    ["Browsers", "—", "Chrome, Firefox, Safari, Edge", "Manual UAT, crawler, theme and language checks"],
  ], [1900, 2100, 2900, 2738], "Test environments"),
  ...table(["Account", "Role", "Purpose"], [
    ["Administrator demo account", "Admin", "Administration, approvals, reports"],
    ["Agent demo account", "Agent", "Request processing"],
    ["User demo account", "User", "Portal, surveys, chatbot"],
  ], [3600, 1600, 4438], "Test accounts (Development only, created by the seed)"),
  P("Test data: the development seed creates departments, teams, catalog items, SLA policies, a business-hours calendar with holidays, knowledge-base articles and sample requests. For performance tests a separate harness generates 1000 requests. All test data is fictional; no personal data of real people was used."),
);

// 5. Automated tests
add(H1("5. Automated Test Results"),
  H2("5.1 Overall Result"),
  P("The final run of the full suite on 3 December 2026 (macOS, .NET 10) executed **1266 test cases: 1261 passed, 0 failed and 5 skipped**. The 1266 cases come from 872 test methods; `[Theory]` methods run once per data row. The 5 skipped cases are the SQL Server performance measurements (`[PerfFact]`), which only run when the environment variable `SERVICEDESK_PERF=1` is set, because they need a real SQL Server instead of the in-memory database."),
  ...table(["Metric", "Value"], [
    ["Test files", "81 (44 unit and rule test files, 37 integration test files)"],
    ["Test methods", "872 (766 `[Fact]`, 101 `[Theory]`, 5 `[PerfFact]`)"],
    ["Executed test cases", "1266"],
    ["Passed", "1261 (99.6%)"],
    ["Failed", "0"],
    ["Skipped", "5 (opt-in performance tests)"],
    ["Test code size", "19,843 lines"],
  ], [3600, 6038], "Automated test metrics"),
  H2("5.2 Distribution by Functional Area"),
  ...figure("img/t_areas.png", "Automated test methods by functional area", { maxW: 6.4 }),
  ...table(["Area", "Methods", "Main test classes"], [
    ["Sign-in, OTP and sessions", "42", "`LoginOtpFlowTests`, `GirisVeOturumSmokeTests`, `SifrePolitikasiSmokeTests`, `PasswordRulesTests`, `PhoneRulesTests`"],
    ["Authorization and security", "70", "`AuthorizationMatrixTests`, `AuthorizationCoverageTests`, `AntiforgeryCoverageTests`, `GuvenlikTaramasiTests`, `InternalNoteLeakTests`, `CriticalAuditTests`"],
    ["Requests and workflow", "114", "`TicketWorkflowTests`, `TicketLifecycleTests`, `TicketOperationsSmokeTests`, `TicketConcurrencyTests`, `PortalSmokeTests`, `AgentPanelSmokeTests`"],
    ["SLA and escalation", "63", "`SlaCalculatorTests`, `WorkflowSlaTests`, `EskalasyonSmokeTests`, `BackgroundJobTimingTests`, `DepartmentSlaComplianceTests`"],
    ["Change approvals", "11", "`ApprovalPolicyTests`"],
    ["Catalog, organisation and users", "129", "`CatalogRulesTests`, `UserCsvImportTests`, `UserInviteFlowTests`, `UserLifecycleTests`, `UserAnonymizationTests`, `AdminSmokeTests`"],
    ["ISO quality modules", "184", "`NonconformityFlowTests`, `AutoNonconformityTests`, `SurveyPolicyTests`, `KnowledgePublishingTests`, `ManagementReviewTests`, `KpiDashboardConsistencyTests`"],
    ["Notifications", "8", "`BildirimSmokeTests`"],
    ["Chatbot and search", "107", "`ChatbotTests`, `ChatbotFlowTests`, `ChatbotAnswerQualityTests`, `SearchTests`, `SearchApiSmokeTests`"],
    ["Reports and CSV", "34", "`ReportCsvTests`, `ListCsvFilterTests`, `TicketListCsvTests`, `CsvHeaderLanguageTests`, `FilterUrlStateTests`"],
    ["Uploads and attachments", "55", "`UploadPolicyTests`, `AttachmentPolicyTests`, `AttachmentSmokeTests`"],
    ["UI texts, dates and operations", "50", "`EkranMetinleriTests`, `UiTarihTests`, `CanliOrtamTests`, `QaBirimTests`, `DemoVeriSabitlemeTests`"],
    ["Performance (opt-in)", "5", "`ListPerformanceTests`"],
  ], [2700, 1000, 5938], "Test classes per area"),
  H2("5.3 Coverage Scans"),
  P("Two tests protect the whole application rather than a single feature. They use reflection to find every controller action and fail if a new action is added without protection:"),
  ...bullets([
    "`AuthorizationCoverageTests` – every controller action has an explicit authorization rule (`[AuthorizeRole]` or a deliberate anonymous exception).",
    "`AntiforgeryCoverageTests` – every POST action that receives a form validates the anti-forgery token; JSON endpoints validate it through a request header.",
    "`AuthorizationMatrixTests` – User, Agent and Admin accounts request the main pages and the expected 200 / 403 / redirect result is checked for each role.",
  ]),
);

// 6. CI
add(H1("6. Continuous Integration Results"),
  P("The GitHub Actions workflow `.github/workflows/ci.yml` runs on every push and pull request to `main`. The table below shows the latest run at the time of writing (commit `31a6312`, 3 December 2026, 20:42 UTC). The previous run was cancelled automatically by the pipeline's concurrency rule because a newer commit was pushed one minute later."),
  ...figure("img/cicd.png", "CI/CD pipeline jobs", { maxW: 6.3 }),
  ...table(["Job", "Runner", "Result", "Duration"], [
    ["Build & test", "windows-latest", "**Success** – restore, Release build, all tests, NuGet vulnerability scan, test report uploaded", "2 min 37 s"],
    ["Migrations on SQL Server 2022", "ubuntu-latest + service container", "**Success** – all 37 migrations applied to an empty database; no pending model changes", "1 min 6 s"],
    ["Build & test", "macos-latest", "**Success** – same steps as on Windows", "1 min 51 s"],
    ["Publish deployable package", "ubuntu-latest", "**Success** – `dotnet publish -c Release`, package uploaded as a build artifact", "41 s"],
  ], [2300, 2100, 4038, 1200], "GitHub Actions results (run for commit 31a6312)"),
  P("The run produced three build artifacts: `test-results-windows-latest` (2.9 MB) and `test-results-macos-latest` (2.7 MB) with the TRX test reports, and `servicedesk-31a6312…` (34.6 MB), the deployable package. All four jobs finished successfully, so the pipeline result for this commit is **green**."),
  ...figure("img/t_ci.png", "Duration of the main steps of the Windows build-and-test job", { maxW: 6.3 }),
  P("The only annotation of the run is a GitHub platform warning that the `checkout`, `setup-dotnet` and `upload-artifact` actions (v4) target Node.js 20, which GitHub now runs on Node.js 24. It does not affect the result; moving to the next major versions of these actions is listed as a follow-up in Section 12."),
);

// 7. UAT
const short = (t, n = 120) => { t = t.replace(/\*\*/g, "").replace(/\s+/g, " ").trim(); return t.length > n ? t.slice(0, n - 1).replace(/\s+\S*$/, "") + " …" : t; };
add(H1("7. User Acceptance Test Results"),
  P("The acceptance test consists of 96 scenarios grouped by role and module. Each scenario has a precondition, steps, an expected result, the actual result and the evidence (usually an automated end-to-end test that repeats the scenario, plus a manual check). The complete table is in `docs/test/uat-acceptance-test.md`; Appendix A lists all scenarios with their results."),
  ...figure("img/t_uat.png", "UAT results by section", { maxW: 6.3 }),
  ...table(["Section", "Role", "Scenarios", "Passed (first run)", "Passed (after fix)", "Failed"], [
    ["A. Sign-in, OTP and account", "All", "10", "9", "1", "0"],
    ["B. User portal", "User", "14", "12", "2", "0"],
    ["C. Agent panel", "Agent", "15", "12", "3", "0"],
    ["D. Administration", "Admin", "21", "16", "5", "0"],
    ["E. ISO quality modules", "Agent / Admin", "18", "14", "4", "0"],
    ["F. Reports, KPI and CSV export", "Admin", "10", "8", "2", "0"],
    ["G. Authorization matrix and error screens", "All", "8", "6", "2", "0"],
    ["**Total**", "", "**96**", "**77**", "**19**", "**0**"],
  ], [3300, 1400, 1100, 1300, 1400, 1138], "UAT summary"),
  P("A scenario marked \"passed after fix\" revealed a defect when it was first run. The defect was fixed in the same session, a regression test was added, and the scenario was run again and passed. These defects are listed in Section 8."),
  H2("7.1 Manual Run on the Real Application"),
  P("In addition to the automated UAT, 24 representative scenarios were run by hand on the real application (macOS, Docker SQL Server 2022, Chrome) on 3 December 2026. All 24 passed; 5 of them passed after a defect was fixed (B-01 … B-05 in Section 8). The run also confirmed the setup: `/health` reported Healthy with all migrations applied."),
  ...table(["#", "UAT", "Role", "Check", "Result"], [
    ["1–2", "G-01, G-02", "User, Agent", "Password step, OTP channel, role-based redirect", "Passed"],
    ["3–4", "P-01, P-02", "User", "Required-field messages; new request with attachment and SLA target", "Passed (B-04 fixed)"],
    ["5–9", "D-01 … D-07", "Agent", "Take over, reply with time spent, internal note, resolve with resolution code", "Passed (B-02 fixed)"],
    ["10", "K-12, K-13", "User", "Low survey score opens a nonconformity", "Passed"],
    ["11–12", "Z-02, P-13", "User", "Admin pages blocked; unknown request shows not-found page", "Passed"],
    ["13", "Chatbot", "User", "Answer with knowledge-base article link", "Passed"],
    ["14–17", "SLA, reports", "Admin", "SLA policies and calendars, department SLA report, management review", "Passed (B-01 fixed)"],
    ["18–22", "R-01, Y-20, D-15", "Admin", "CSV export, forced sign-out in audit log, approvals, knowledge base, users", "Passed (B-03 fixed)"],
    ["23", "Theme", "Admin", "Dark theme contrast (35 pages measured, ≥ 4.5:1)", "Passed (B-05 fixed)"],
    ["24", "Language", "All", "TR / EN switch on all main pages", "Passed"],
  ], [700, 1500, 1200, 4400, 1838], "Manual UAT run (summary)"),
);

// 8. Defects
const D = (id, src, area, sev, desc, res) => [id, src, area, sev, desc, res];
const defects = [
  D("BUG-001", "Security", "Uploads", "High", "Stored XSS through the attachment file name", "Fixed"),
  D("BUG-002", "Security", "Libraries", "Medium", "jquery-validation 1.19.5 affected by CVE-2025-3573", "Mitigated"),
  D("BUG-003", "Security", "Operations", "Low", "DevLogin returned 400 instead of 404 in Production", "Fixed"),
  D("BUG-004", "Security", "Platform", "Medium", "Security headers (CSP, X-Frame-Options, nosniff …) missing", "Fixed"),
  D("UAT-01", "Y-07, Y-12", "Users", "Medium", "Empty required field on user edit / invitation produced a 500 error page", "Fixed"),
  D("UAT-02", "SDS-350", "UI", "Low", "Date formats written by hand in 11 places; risk of wrong time zone", "Fixed"),
  D("UAT-03", "SDS-350", "Platform", "Medium", "Culture not pinned: numbers and month names depended on the OS language", "Fixed"),
  D("UAT-04", "SDS-302", "UI", "Low", "Same validation rule worded differently on each screen", "Fixed"),
  D("UAT-05", "SDS-303", "UI", "Low", "Empty lists did not distinguish \"no data\" from \"no match for filter\"", "Fixed"),
  D("UAT-06", "K-12", "Surveys", "Medium", "Answers of a deactivated survey question disappeared from the report", "Fixed"),
  D("UAT-07", "K-16", "Uploads", "High", "Orphan file scan treated nonconformity evidence as orphans (could delete evidence)", "Fixed"),
  D("UAT-08", "K-17", "Search", "Low", "A query of only punctuation or stop words returned the entire list", "Fixed"),
  D("UAT-09", "K-18", "API", "Low", "Rate-limited JSON endpoint returned 429 with an HTML body", "Fixed"),
  D("UAT-10", "K-18", "API", "Low", "`Retry-After` header was never sent on 429 responses", "Fixed"),
  D("UAT-11", "P-01", "Portal", "Low", "Required-field messages appeared half in English", "Fixed"),
  D("UAT-12", "P-03", "Catalog", "Medium", "Catalog default priority applied only in JavaScript, not on the server", "Fixed"),
  D("UAT-13", "D-11", "Requests", "High", "A person who could not see a request could be added as a follower", "Fixed"),
  D("UAT-14", "D-12", "Requests", "Low", "Tags differing only in spaces or case counted as different tags", "Fixed"),
  D("UAT-15", "Y-01, Y-04", "Catalog", "Medium", "Items under a deactivated parent still offered in the new request form", "Fixed"),
  D("UAT-16", "Y-14", "Users", "Medium", "User CSV import rejected comma-separated files", "Fixed"),
  D("UAT-17", "Y-14", "Users", "Low", "Empty rows shifted the row numbers in the import error report", "Fixed"),
  D("UAT-18", "Y-15", "Users", "Medium", "Invalid e-mail addresses (e.g. `a@@b`) could be saved", "Fixed"),
  D("UAT-19", "Y-15", "Users", "Low", "Skipped import rows were shown only as a count, not by name", "Fixed"),
  D("UAT-20", "Z-02, Z-03", "Authorization", "Low", "Users redirected from a forbidden page saw no explanation", "Fixed"),
  D("UAT-21", "Z-07", "UI", "Low", "413 error page showed a wrong upload limit", "Fixed"),
  D("UAT-22", "R-03", "Reports", "Medium", "Decimal point in CSV made Turkish Excel read numbers as text", "Fixed"),
  D("UAT-23", "Y-18", "Privacy (KVKK)", "High", "Requester name still readable on requests after anonymization", "Fixed"),
  D("UAT-24", "Y-18", "Privacy (KVKK)", "High", "Old name and e-mail remained in audit record details", "Fixed"),
  D("UAT-25", "Y-18", "Privacy (KVKK)", "High", "Anonymization wrote the real name into a new audit record", "Fixed"),
  D("UAT-26", "Y-20", "Audit", "Medium", "Event type filter on the audit log did not narrow the list", "Fixed"),
  D("UAT-27", "R-04, R-05", "Reports", "Medium", "CSV export was cut silently at the 50,000-row limit", "Fixed"),
  D("UAT-28", "R-09", "UI", "Low", "Empty filter fields cluttered the address bar", "Fixed"),
  D("B-01", "Manual run", "SLA", "Low", "SLA version column showed the text `v@p.Version`", "Fixed"),
  D("B-02", "Manual run", "Portal", "Medium", "Agents' time spent was visible to the requester", "Fixed"),
  D("B-03", "Manual run", "UI", "Low", "Info boxes stayed white in the dark theme", "Fixed"),
  D("B-04", "Manual run", "Portal", "Low", "Field label \"Subject\" but message said \"Title is required\"", "Fixed"),
  D("B-05", "Manual run", "UI", "Medium", "Menus and some texts unreadable in the dark theme (contrast 1.05:1)", "Fixed"),
];
add(H1("8. Defect Report"),
  P("Defects were recorded in the shared bug list (Google Sheets, template `docs/qa/bug-list-template.csv`), prioritised by severity and fixed in the same sprint. Every fix was accompanied by a regression test where the defect could be tested automatically. In total **37 defects** were found: 6 high, 14 medium and 17 low. **36 were fixed and 1 was mitigated; none is open.**"),
  ...figure("img/t_defects.png", "Defects by source and severity", { maxW: 6.3 }),
  ...table(["ID", "Found in", "Area", "Severity", "Description", "Status"], defects, [1100, 1150, 1250, 950, 4188, 1000], "Defect list"),
  P("Besides these defects the UAT sessions recorded 12 observations that were analysed and closed without a code change (for example environment limitations of the in-memory test database, or a scenario row that was itself wrong). They are documented with their reasons in the findings section of `docs/test/uat-acceptance-test.md`."),
);

// 9. Security
add(H1("9. Security Test Results"),
  P("The security review followed the OWASP Top 10. Automated tests cover the checks that can be repeated on every build; the review report is `docs/qa/security-review.md`."),
  ...table(["OWASP category", "Test / evidence", "Result"], [
    ["A01 Broken access control", "`AuthorizationCoverageTests`, `AuthorizationMatrixTests`, portal ownership tests (404 for other users' requests), open-redirect checks", "Passed"],
    ["A02 Cryptographic failures", "Password hashing (PBKDF2), OTP generation and constant-time comparison, token hashing tests", "Passed"],
    ["A03 Injection", "`GuvenlikTaramasiTests` (XSS payloads in file names, comments, search); no raw SQL in the code base", "Passed after BUG-001 fix"],
    ["A04 Insecure design", "OTP send limit (4), code attempts (5), lockout (5 / 15 min), rate limiting, single session", "Passed"],
    ["A05 Security misconfiguration", "`CanliOrtamTests` (Production: no DevLogin, no seed, no LocalDB), security header tests", "Passed after BUG-003/004 fixes"],
    ["A06 Vulnerable components", "NuGet vulnerability scan in CI, client library scan", "Mitigated (BUG-002)"],
    ["A07 Authentication failures", "`LoginOtpFlowTests`, `GirisVeOturumSmokeTests`, `SifrePolitikasiSmokeTests`", "Passed"],
    ["A08 Integrity failures", "`AntiforgeryCoverageTests` (all form POSTs and JSON endpoints)", "Passed"],
    ["A09 Logging and monitoring", "`HataIzlemeKoduTests`, `CriticalAuditTests`", "Passed"],
    ["A10 SSRF", "Code review: no server-side request built from user input", "Passed"],
  ], [2300, 5400, 1938], "Security test results"),
);

// 10. Performance
add(H1("10. Performance Test Results"),
  P("Response time and number of SQL queries were measured for 20 screens with 1000 demo requests on SQL Server, before and after the optimisation work (pagination, composite indexes, replacing many `COUNT` queries with single conditional sums). Each \"after\" value is the mean of two runs; differences under 5 ms were treated as noise. Details: `docs/reports/performance-report.md`."),
  ...figure("img/chart_perf.png", "Server response time before and after optimisation", { maxW: 6.2 }),
  ...figure("img/chart_queries.png", "SQL queries per page load (log scale)", { maxW: 6.2 }),
  ...table(["Screen", "Before", "After", "Change"], [
    ["Portal – my requests", "40.9 ms, 3 queries", "9.2–9.3 ms, 5 queries", "≈ 77% faster (pagination, counters in one query)"],
    ["Nonconformities", "63.9 ms, 8 queries", "14.9–21.4 ms, 9 queries", "≈ 70% faster (pagination)"],
    ["Management review report", "35.6 ms, 48 queries", "26.7–27.4 ms, 27 queries", "21 fewer queries"],
    ["Dashboard", "35.2 ms, 27 queries", "23.7–42.3 ms, 19 queries", "8 fewer queries"],
    ["All 20 screens", "230 queries", "201 queries", "29 fewer queries"],
  ], [2600, 2000, 2200, 2838], "Main performance results"),
  P("`ListPerformanceTests` keeps these measurements repeatable; `KpiDashboardConsistencyTests` proves that the optimised dashboard counters give exactly the same numbers as the old separate queries."),
);

// 11. Other non-functional
add(H1("11. Other Quality Checks"),
  H2("11.1 Chatbot Answer Quality"),
  P("15 questions (9 with a matching knowledge-base article, 6 without) were asked to the support assistant's retrieval rule (`ChatbotAnswerQualityTests`). The rule favours precision: it rarely suggests a wrong article, and questions it cannot answer go to the unanswered-questions list for new articles."),
  ...figure("img/t_chatbot.png", "Confusion matrix of the chatbot answer rule", { maxW: 3.6 }),
  ...table(["Metric", "Value"], [["Accuracy", "12 / 15 (80%)"], ["Precision", "7 / 8 (87.5%)"], ["Recall", "7 / 9 (77.8%)"]], [3600, 6038], "Chatbot answer quality"),
  P("The two false negatives are caused by Turkish suffixes (word forms that do not match exactly); stemming or SQL Server full-text search is recorded as future work."),
  H2("11.2 Usability, Language and Theme"),
  ...bullets([
    "**Dark theme contrast:** text contrast was measured automatically on 35 pages, open menus and the chat window; all texts reach at least 4.5:1 after the B-05 fix.",
    "**English interface:** a crawl of 46 pages in English mode found only user-entered data (request titles, comments, articles) in Turkish, which is by design.",
    "**Interface texts:** `EkranMetinleriTests` and `UiTarihTests` check validation messages, empty-state texts and date formats on the main screens.",
    "**Browsers:** the manual UAT used Chrome; the crawler in `ServiceDesk/tools/browser-test` visits all links for each role in Chrome, Firefox, Safari (WebKit) and Edge and reports broken links, console errors and CSP violations.",
  ]),
  H2("11.3 Production Readiness"),
  ...bullets([
    "`CanliOrtamTests` starts the real application in the Production environment and checks that DevLogin, demo seeding and LocalDB are refused.",
    "`/health` returns database connectivity and applied / pending migration counts; verified as Healthy in the manual run.",
    "The CI database job proves that the 37 migrations build the schema from an empty database.",
  ]),
);

// 12. Requirements coverage
add(H1("12. Requirements Coverage"),
  P("Every requirement in the final traceability matrix (`docs/standards/rtm-final.md`) is linked to at least one automated test or UAT scenario, and all of them passed."),
  ...table(["Requirement", "Description", "Verified by", "Result"], [
    ["FR-AUTH-01", "E-mail + password sign-in", "`LoginOtpFlowTests`, UAT G-*", "Pass"],
    ["FR-AUTH-02", "Multi-channel OTP verification", "`GirisVeOturumSmokeTests`, `OtpGonderimSiniriTests`", "Pass"],
    ["FR-AUTH-03", "Role-based access", "`AuthorizationMatrixTests`, `AuthorizationCoverageTests`", "Pass"],
    ["FR-AUTH-04", "Session limits and lockout", "`MutlakOturumSuresiTests`, UAT G-*", "Pass"],
    ["FR-TKT-01", "Portal request creation + attachment", "`PortalSmokeTests`, `AttachmentSmokeTests`", "Pass"],
    ["FR-TKT-02", "Request lifecycle / status", "`TicketLifecycleTests`, `TicketWorkflowTests`", "Pass"],
    ["FR-TKT-03", "Assignment, bulk assignment, workload", "`AgentWorkloadRankingTests`, `TicketOperationsSmokeTests`", "Pass"],
    ["FR-TKT-04", "Soft-delete archive", "`TicketArchiveHistoryTests`, UAT Y-16", "Pass"],
    ["FR-TKT-05", "Change request + approval chain", "`ApprovalPolicyTests`, UAT D-15", "Pass"],
    ["FR-SLA-01", "Priority-based SLA + business hours", "`SlaCalculatorTests`, `WorkflowSlaTests`", "Pass"],
    ["FR-SLA-02", "SLA monitoring / escalation", "`EskalasyonSmokeTests`", "Pass"],
    ["FR-SLA-03", "SLA policy / calendar management", "`AuthorizationMatrixTests`, `SlaPolicyScreenTests`", "Pass"],
    ["FR-CAT-01", "Category / department / team catalog", "`KatalogSmokeTests`, `CatalogRulesTests`", "Pass"],
    ["FR-ISO-01", "Nonconformity process", "`NonconformityFlowTests`, `NonconformityClosureTests`", "Pass"],
    ["FR-ISO-02", "Automatic NC (SLA / CSAT)", "`AutoNonconformityTests`", "Pass"],
    ["FR-ISO-03", "Satisfaction survey / CSAT", "`SurveySmokeTests`, `SurveyPolicyTests`", "Pass"],
    ["FR-ISO-04", "Knowledge base + versions", "`KnowledgeSmokeTests`, `KnowledgePublishingTests`", "Pass"],
    ["FR-ISO-05", "Management review (9.3)", "`ManagementReviewTests`, `ReportCsvTests`", "Pass"],
    ["FR-RPT-01", "Reports and CSV export", "`ReportCsvTests`, `DepartmentSlaComplianceTests`, `ListCsvFilterTests`", "Pass"],
    ["FR-RPT-02", "Dashboard KPI", "`KpiDashboardConsistencyTests`", "Pass"],
    ["FR-SEC-01", "Anti-forgery / CSRF", "`AntiforgeryCoverageTests`", "Pass"],
    ["FR-SEC-02", "Security headers / XSS", "`GuvenlikTaramasiTests`", "Pass"],
    ["FR-SEC-03", "KVKK anonymization / PII masking", "`UserAnonymizationTests`, `UserLifecycleTests`", "Pass"],
    ["FR-SEC-04", "Audit log", "`CriticalAuditTests`, `AdminCriticalAuditTests`", "Pass"],
    ["FR-BOT-01", "Chatbot RAG + unanswered questions", "`ChatbotTests`, `ChatbotFlowTests`", "Pass"],
    ["FR-UPL-01", "Upload validation, retention, orphan scan", "`UploadPolicyTests`, `AttachmentSmokeTests`", "Pass"],
    ["NFR-PERF-01", "List performance / indexes", "`ListPerformanceTests`, performance report", "Pass"],
    ["NFR-REL-01", "Health endpoint, production readiness", "`HealthUcuTests`, `CanliOrtamTests`", "Pass"],
    ["NFR-OPS-01", "Cross-platform setup", "CI matrix (Windows, macOS, Linux), manual run on macOS", "Pass"],
    ["NFR-QA-01", "Automated regression suite", "`qa-check` scripts, CI", "Pass"],
    ["NFR-UX-01", "Turkish / English UI, readable themes", "Manual UAT 23–24, `CsvHeaderLanguageTests`", "Pass"],
  ], [1500, 3000, 4138, 1000], "Requirement-to-test traceability"),
);

// 13. Limitations, conclusion
add(H1("13. Known Limitations and Residual Risks"),
  ...table(["Item", "Risk", "Handling"], [
    ["Simulated SMS / WhatsApp / antivirus / LLM", "Real providers not tested", "Interfaces tested with simulated implementations; to be tested when a provider is connected"],
    ["In-memory SQLite in automated tests", "Differences from SQL Server (e.g. `rowversion`, collation)", "SQL Server covered by the CI migration job, opt-in performance tests and the manual run"],
    ["Search with `LIKE '%…%'`", "Slower on very large data; Turkish suffixes reduce recall", "Recorded as future work (full-text search, stemming)"],
    ["No load test", "Behaviour with many concurrent users unknown", "Single-user response times well under 50 ms; load test recommended before production"],
    ["GitHub Actions v4 actions on Node.js 20", "Platform deprecation warning", "Upgrade actions to their next major versions"],
  ], [2700, 3000, 3938], "Limitations and residual risks"),
);
add(H1n("14. Conclusion and Sign-off"),
  P("All planned test activities were completed. The automated suite runs without failures on macOS and Windows (locally and in CI), the database schema builds from scratch on SQL Server 2022, all 96 acceptance scenarios and all 24 manual scenarios pass, and every defect found during testing has been fixed or mitigated. Every functional and non-functional requirement is covered by at least one passing test. The ServiceDesk application is therefore **accepted for final delivery**."),
  ...table(["Name", "Student ID", "Role", "Decision", "Date"], [
    ["Onur Akyüz", "2200005590", "Team Lead", "Approved", "3 Dec 2026"],
    ["Emirhan Mollahüseyinoğlu", "2100005226", "Developer", "Approved", "3 Dec 2026"],
    ["Rana Neslihan Kurt", "2300006496", "Developer", "Approved", "3 Dec 2026"],
    ["Zeynep Avcı", "2300007578", "Developer", "Approved", "3 Dec 2026"],
  ], [2900, 1600, 1500, 1800, 1838], "Test report sign-off"),
);

// AI
add(H1("15. AI Usage Statement"),
  P("In accordance with İstanbul Kültür University regulations, the project team declares that generative AI tools were used during the project: **Claude Opus** (Anthropic) and **Grok Build** (formerly Cursor IDE; SpaceX AI division, formerly xAI) in the coding and testing work, and **Claude Opus**, **Google Gemini 3.1 Pro** and **Google Gemini 4 Neon** for general support. In testing, AI tools helped to write automated tests, analyse failures and draft this report and its charts. All test results in this report come from real test runs, the GitHub Actions pipeline and the team's own UAT records; they were checked by the team, which takes full responsibility for the report."),
);

// Appendix A
add(H1("Appendix A. UAT Scenario Results"),
  P("Steps are shortened; the full preconditions, expected and actual results and evidence are in `docs/test/uat-acceptance-test.md`."),
  ...table(["ID", "Role", "Scenario (steps)", "Result"],
    uatData.map((r) => [r.id, r.role, short(r.steps.replace(/`/g, ""), 125), r.status.replace("Passed (after the fixes)", "Passed after fix").replace("Passed (after the fix)", "Passed after fix")]),
    [800, 1300, 5938, 1600], "All 96 UAT scenarios"),
);

// ---------- document ----------
const doc = new Document({
  creator: "ServiceDesk project team",
  title: "ServiceDesk – Test Results Report",
  description: "SEN0421 test results report",
  styles: {
    default: { document: { run: { font: FONT, size: 24, color: INK }, paragraph: { spacing: { after: 120, line: 288, lineRule: LineRuleType.AUTO } } } },
    paragraphStyles: [
      { id: "Heading1", name: "Heading 1", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: FONT, size: 34, bold: true, color: TEAL }, paragraph: { spacing: { before: 120, after: 200 }, keepNext: true, outlineLevel: 0,
          border: { bottom: { style: BorderStyle.SINGLE, size: 8, color: TEAL, space: 4 } } } },
      { id: "Heading2", name: "Heading 2", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: FONT, size: 28, bold: true, color: INK }, paragraph: { spacing: { before: 280, after: 120 }, keepNext: true, outlineLevel: 1 } },
      { id: "Heading3", name: "Heading 3", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: FONT, size: 24, bold: true, italics: true, color: INK }, paragraph: { spacing: { before: 200, after: 80 }, keepNext: true, outlineLevel: 2 } },
      { id: "Caption", name: "Caption", basedOn: "Normal", next: "Normal",
        run: { font: FONT, size: 20, italics: true, color: MUTED }, paragraph: { spacing: { before: 60, after: 200 } } },
      { id: "TitleSmall", name: "Title Small", basedOn: "Normal", next: "Normal",
        run: { font: FONT, size: 30, bold: true, color: TEAL }, paragraph: { spacing: { before: 0, after: 200 }, keepNext: true } },
    ],
  },
  numbering: {
    config: [
      { reference: "bul", levels: [
        { level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 270 } } } },
        { level: 1, format: LevelFormat.BULLET, text: "–", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 1000, hanging: 270 } } } },
      ] },
      { reference: "num", levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 300 } } } }] },
    ],
  },
  features: { updateFields: true },
  sections: [
    { properties: { page: { size: { width: 11906, height: 16838 }, margin: { top: 1418, bottom: 1418, left: 1134, right: 1134 } }, titlePage: true },
      headers: {
        default: new Header({ children: [new Paragraph({ border: { bottom: { style: BorderStyle.SINGLE, size: 4, color: RULE, space: 4 } },
          tabStops: [{ type: TabStopType.RIGHT, position: CONTENT_W }],
          children: [new TextRun({ text: "ServiceDesk – Test Results Report", size: 18, color: MUTED }), new TextRun({ text: "\tSEN0421 · İstanbul Kültür University", size: 18, color: MUTED })] })] }),
        first: new Header({ children: [new Paragraph({ children: [] })] }),
      },
      footers: {
        default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [new TextRun({ text: "Page ", size: 18, color: MUTED }), new TextRun({ children: [PageNumber.CURRENT], size: 18, color: MUTED }), new TextRun({ text: " of ", size: 18, color: MUTED }), new TextRun({ children: [PageNumber.TOTAL_PAGES], size: 18, color: MUTED })] })] }),
        first: new Footer({ children: [new Paragraph({ children: [] })] }),
      },
      children: [...cover, ...front, ...body] },
  ],
});
Packer.toBuffer(doc).then((buf) => { fs.writeFileSync("ServiceDesk-Test-Results-Report.docx", buf); console.log("written", buf.length); });
