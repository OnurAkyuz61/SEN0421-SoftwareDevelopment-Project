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
  new Paragraph({ alignment: AlignmentType.CENTER, border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: TEAL, space: 14 } }, spacing: { after: 600 }, children: [new TextRun({ text: "Source Code Technical Documentation", italics: true, size: 30, color: MUTED })] }),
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
const front = [
  new Paragraph({ children: [new PageBreak()] }),
  new Paragraph({ style: "TitleSmall", children: [new TextRun("Document Control")] }),
  ...table(["Item", "Value"], [
    ["Document", "ServiceDesk – Source Code Technical Documentation"],
    ["Course", "SEN0421 – Software Development with Standards (2026–2027 Fall)"],
    ["Institution", "İstanbul Kültür University, Faculty of Engineering"],
    ["Project code", "SDS-07 – ISO 9001-aligned IT Service Desk"],
    ["Version / status", "1.0 – Final delivery"],
    ["Date", "3 December 2026"],
    ["Software baseline", "Git branch `main`, ASP.NET Core 10 (net10.0), 37 EF Core migrations"],
    ["Standards followed", "ISO 9001:2015, IEEE 1016-2009 (design), IEEE 1012-2016 (V&V), IEEE 829 style test records"],
    ["Related documents", "`docs/standards/ieee-1016-design.md`, `docs/standards/ieee-1012-vv-report.md`, `docs/standards/rtm-final.md`, `docs/test/uat-acceptance-test.md`, `docs/guides/user-guide.md`"],
  ], [2600, 7038]),
  new Paragraph({ style: "TitleSmall", pageBreakBefore: true, children: [new TextRun("Revision History")] }),
  ...table(["Version", "Date", "Sprint", "Changes", "Approved by"], [
    ["0.1", "23 Oct 2026", "Sprint 1", "First draft: introduction, scope, roles and technology stack; layered MVC architecture; core entity model (Ticket, AppUser, Attachment, SlaPolicy); e-mail + password sign-in; portal request creation; seed SLA targets", "Onur Akyüz (Team Lead)"],
    ["0.2", "6 Nov 2026", "Sprint 2", "Added OTP sign-in sequence and session rules; AuthorizeRole access control; soft-delete archive; SLA calculation, SLA monitor and escalation flow; change management with multi-step approval; catalog; notifications; RowVersion concurrency; requirements traceability table started", "Onur Akyüz (Team Lead)"],
    ["0.3", "20 Nov 2026", "Sprint 3", "Added ISO 9001 modules: nonconformity lifecycle and automatic NC, knowledge base with versions, satisfaction surveys and CSAT, management review (clause 9.3); RAG chatbot design; test strategy with unit / integration tests; ER diagram updated", "Onur Akyüz (Team Lead)"],
    ["0.4", "30 Nov 2026", "Sprint 4", "Added SLA administration, bulk assignment, report set, upload retention and orphan scan, KVKK anonymization, CSV formula-injection protection; security design (OWASP Top 10, security headers); .NET 8 → .NET 10 migration; health endpoint and go-live operations", "Onur Akyüz (Team Lead)"],
    ["0.9", "2 Dec 2026", "Sprint 4", "Added performance results (1000-request measurement, indexes), UAT results (96/96), security defect list; Turkish / English interface and dark-theme design; deployment view and configuration tables", "Onur Akyüz (Team Lead)"],
    ["1.0", "3 Dec 2026", "Sprint 4", "Final delivery: GitHub Actions CI/CD pipeline section, final test totals (1266 tests, 0 failed), interface screenshots, project management charts, limitations, AI usage statement and appendices", "Onur Akyüz (Team Lead)"],
  ], [850, 1250, 950, 4888, 1700], "Revision history"),
  new Paragraph({ style: "TitleSmall", pageBreakBefore: true, children: [new TextRun("Table of Contents")] }),
  new TableOfContents("Table of Contents", { hyperlink: true, headingStyleRange: "1-2" }),
];

// ---------- body ----------
const body = [];
const add = (...xs) => xs.forEach((x) => (Array.isArray(x) ? body.push(...x) : body.push(x)));

// 1 Introduction
add(H1("1. Introduction"),
  H2("1.1 Purpose"),
  P("This document describes the source code of **ServiceDesk**, the IT service desk application built by our team for the SEN0421 Software Development with Standards course. It explains how the system is structured, how its main modules work, how data is stored, how it is secured, tested, built and deployed, so that a new developer, a reviewer or the course instructor can understand and maintain the code without reading every file."),
  P("The project follows the quality management principles of **ISO 9001:2015**: every request is traceable, service levels are measured, nonconformities are recorded and closed with corrective action, customer satisfaction is surveyed and the results feed a management review report. The design description follows the viewpoints of **IEEE 1016**, and verification and validation follow **IEEE 1012**."),
  H2("1.2 Scope"),
  P("ServiceDesk is a web application where employees open IT requests (incidents and change requests), support agents process them under service-level agreements (SLA), and administrators manage approvals, catalogs, users and reports. The delivered scope includes:"),
  ...bullets([
    "Two-step sign-in (password + one-time code over SMS or WhatsApp), three roles (User, Agent, Admin), session and password policies.",
    "Request lifecycle with comments, internal notes, attachments, followers, merge, cancellation, soft-delete archive and full history.",
    "Priority-based SLA with business-hours calendars and holidays, an SLA monitor, warnings and multi-level escalation.",
    "Change management with risk-based multi-step approval chains, delegation and a CAB requirement for high-risk changes.",
    "ISO 9001 processes: nonconformity records (manual and automatic), satisfaction surveys (CSAT), knowledge base with approval and versions, management review report (clause 9.3).",
    "Notifications (in-app, email, SMS) with a retrying message queue, daily digest and user preferences.",
    "A support assistant (chatbot) that answers from published knowledge-base articles (retrieval-augmented generation).",
    "Dashboards, KPI snapshots, CSV exports, audit log, KVKK anonymization, Turkish/English interface and light/dark themes.",
    "An automated test suite of 1266 tests and a GitHub Actions CI/CD pipeline.",
  ]),
  P("Deliberately out of scope: single sign-on / Active Directory, real SMS/WhatsApp gateways, a configuration management database (CMDB), a real antivirus engine and a production LLM key. These integrations are represented by interfaces with simulated implementations so that real providers can be plugged in later."),
  H2("1.3 Definitions and Acronyms"),
  ...table(["Term", "Meaning"], [
    ["SLA", "Service Level Agreement – target first-response and resolution times per priority"],
    ["OTP", "One-Time Password – 6-digit code used as the second sign-in factor"],
    ["NC", "Nonconformity – an ISO 9001 record of a failure to meet a requirement, with root cause and corrective action"],
    ["CSAT", "Customer Satisfaction score collected by surveys after a request is resolved"],
    ["CAB", "Change Advisory Board – meeting that reviews high-risk changes"],
    ["KB", "Knowledge Base – published help articles used by users and by the chatbot"],
    ["RAG", "Retrieval-Augmented Generation – the chatbot answers using retrieved KB articles as context"],
    ["KVKK", "Turkish Personal Data Protection Law (Law No. 6698)"],
    ["EF Core", "Entity Framework Core – the object-relational mapper used for data access"],
    ["MVC", "Model–View–Controller – the ASP.NET Core web pattern used by the application"],
    ["CI/CD", "Continuous Integration / Continuous Delivery"],
    ["UAT", "User Acceptance Test"],
  ], [1700, 7938], "Definitions and acronyms"),
  H2("1.4 References"),
  ...bullets([
    "ISO 9001:2015 – Quality management systems – Requirements.",
    "IEEE 1016-2009 – Standard for Information Technology – Software Design Descriptions.",
    "IEEE 1012-2016 – Standard for System, Software, and Hardware Verification and Validation.",
    "OWASP Top 10 (2021) – Web application security risks.",
    "Microsoft Learn – ASP.NET Core 10 and Entity Framework Core 10 documentation.",
    "Project repository documents under `docs/` (design, V&V report, RTM, UAT, guides, QA reports).",
  ]),
  H2("1.5 Document Overview"),
  P("Section 2 gives the system overview and the user roles. Section 3 summarises the requirements. Sections 4 and 5 present the architecture and the data design. Section 6 describes each module in detail with diagrams. Section 7 covers security, Section 8 the user interface, Section 9 testing and quality assurance, Section 10 the CI/CD pipeline, Section 11 deployment and operations, Section 12 project management, and Section 13 limitations and future work. The AI usage statement and appendices close the document."),
);

// 2 System overview
add(H1("2. System Overview"),
  P("ServiceDesk replaces e-mail and phone based IT support with a single, measurable process. A user describes a problem or a change need on the portal; the request is classified by category and service, gets an SLA, is routed to a team and is worked on by an agent until it is resolved and closed. Every step is written to the request history and to the audit log, which gives the traceability ISO 9001 asks for."),
  ...figure("img/context.png", "System context: actors, main subsystems and external services", { maxH: 6.6 }),
  H2("2.1 User Roles"),
  ...table(["Role", "Main capabilities", "Landing page"], [
    ["User (end user)", "Open incident / change requests with attachments, follow and reply, reopen resolved requests, rate service in surveys, read the knowledge base, ask the support assistant", "`/Portal`"],
    ["Agent (support staff)", "Work the request queue, take over / assign, change status, write public replies and internal notes, record time spent, propose knowledge articles, act as an intermediate approver", "`/Dashboard`"],
    ["Admin (administrator)", "Everything an agent can do plus final approvals, users and invitations, catalog, SLA policies and calendars, escalation and approval-chain rules, nonconformities, reports, audit log, message queue", "`/Dashboard`"],
  ], [1900, 6138, 1600], "User roles"),
  H2("2.2 Technology Stack"),
  ...table(["Layer", "Technology", "Notes"], [
    ["Runtime", ".NET 10 (net10.0), C# 14", "Pinned by `global.json`"],
    ["Web framework", "ASP.NET Core 10 MVC + Razor views", "Server-rendered pages, a few JSON APIs"],
    ["Data access", "Entity Framework Core 10.0.14", "Code-first, 37 migrations, LINQ only (no raw SQL)"],
    ["Database", "Microsoft SQL Server 2022 / LocalDB", "Docker compose file for macOS / Linux"],
    ["Client side", "Bootstrap 5, Chart.js, vanilla JavaScript", "No SPA framework; CSP-safe scripts with nonces"],
    ["Testing", "xUnit, WebApplicationFactory, SQLite in-memory", "1266 automated tests"],
    ["CI/CD", "GitHub Actions", "Windows, macOS and Linux runners"],
    ["Optional services", "SMTP, OpenAI-compatible chat API", "Simulated by logging implementations when not configured"],
  ], [1800, 3900, 3938], "Technology stack"),
);

// 3 Requirements
add(H1("3. Requirements Summary"),
  P("The requirements were collected per sprint in the effort tracker and consolidated in the final requirements traceability matrix (`docs/standards/rtm-final.md`). Each functional (FR) and non-functional (NFR) requirement is linked to the code that implements it and to the automated tests or UAT scenarios that verify it. Table 5 lists the matrix in summary form."),
  ...table(["ID", "Requirement", "Implemented in", "Verified by"], [
    ["FR-AUTH-01/02", "E-mail + password sign-in, multi-channel OTP", "`AccountController`, OTP services", "`LoginOtpFlowTests`, UAT G-01…G-10"],
    ["FR-AUTH-03", "Role-based access control", "`AuthorizeRoleAttribute`", "`AuthorizationMatrixTests`, `AuthorizationCoverageTests`"],
    ["FR-AUTH-04", "Session limits, lockout", "Auth settings, `SessionRegistry`", "`MutlakOturumSuresiTests`"],
    ["FR-TKT-01…04", "Request creation, lifecycle, assignment, archive", "`PortalController`, `TicketsController`, `TicketWorkflow`", "`TicketLifecycleTests`, `TicketWorkflowTests`"],
    ["FR-TKT-05", "Change request + approval chain", "`ApprovalsController`, `ApprovalPolicy`", "`ApprovalPolicyTests`, UAT D-15"],
    ["FR-SLA-01…03", "Business-hours SLA, monitoring, escalation, administration", "`SlaCalculator`, `SlaMonitorService`, `EscalationService`", "`SlaCalculatorTests`, `EskalasyonSmokeTests`"],
    ["FR-CAT-01", "Department / team / category / service catalog", "`CatalogController`, `CatalogRules`", "`CatalogRulesTests`"],
    ["FR-ISO-01/02", "Nonconformity process, automatic NC from SLA / CSAT", "`NonconformitiesController`, NC policies", "`NonconformityFlowTests`, `AutoNonconformityTests`"],
    ["FR-ISO-03", "Satisfaction surveys (CSAT)", "`SurveysController`", "`SurveyPolicyTests`"],
    ["FR-ISO-04", "Knowledge base with approval and versions", "`KnowledgeController`", "`KnowledgePublishingTests`"],
    ["FR-ISO-05", "Management review report (ISO 9001 clause 9.3)", "`ManagementReviewService`", "`ManagementReviewTests`"],
    ["FR-RPT-01/02", "CSV reports, dashboard KPIs", "`ReportsController`, `KpiService`", "`ReportCsvTests`, `KpiDashboardConsistencyTests`"],
    ["FR-SEC-01…04", "CSRF, security headers, KVKK anonymization, audit log", "`SecurityHeaders`, `UserAnonymization`, `AuditService`", "`AntiforgeryCoverageTests`, `CriticalAuditTests`"],
    ["FR-BOT-01", "RAG chatbot with unanswered-question list", "`ChatbotController`, `Services/Chatbot`", "`ChatbotFlowTests`"],
    ["FR-UPL-01", "Upload validation, retention, orphan scan", "`UploadPolicy`, `AttachmentRetentionService`", "`UploadPolicyTests`, `AttachmentSmokeTests`"],
    ["NFR-PERF-01", "List performance, indexes, pagination", "EF indexes, paged queries", "`ListPerformanceTests`, performance report"],
    ["NFR-REL-01", "Health endpoint, production readiness checks", "`HealthEndpoint`, `ProductionReadiness`", "`HealthUcuTests`, `CanliOrtamTests`"],
    ["NFR-OPS-01", "Cross-platform setup", "`setup.sh/.bat`, Docker compose", "README verification table, CI matrix"],
    ["NFR-QA-01", "Automated regression suite", "`ServiceDesk.Tests`", "`qa-check` scripts, CI"],
    ["NFR-UX-01", "Turkish / English UI, readable light and dark themes", "`i18n.js`, `en.json`, `theme.css`", "Manual UAT B-05, English-mode crawl"],
  ], [1450, 2900, 2700, 2588], "Requirements traceability summary"),
);

// 4 Architecture
add(H1("4. Software Architecture"),
  H2("4.1 Architectural Style"),
  P("ServiceDesk is a **layered monolith** built on the ASP.NET Core MVC pattern. A single deployable unit keeps installation and grading simple, while the code is split into layers with one-way dependencies: views call controllers, controllers call rule classes and services, and services use the EF Core `AppDbContext`. Business rules that do not need the database (for example the request state machine, approval policy, SLA arithmetic and password rules) are pure classes so that they can be unit-tested without a web host."),
  ...figure("img/layers.png", "Layered architecture of the ServiceDesk application", { maxH: 7.2 }),
  H2("4.2 Source Code Organisation"),
  ...table(["Folder", "Content"], [
    ["`Controllers/` (26)", "MVC and API controllers: Account, Portal, Tickets, Approvals, Dashboard, Reports, Users, Catalog, SlaPolicies, SlaCalendars, EscalationRules, ApprovalChainRules, Knowledge, Nonconformities, Surveys, Notifications, Chatbot, Attachments, Profile, plus JSON APIs (PortalApi, SearchApi, ReportsApi, AgentsApi, Enums)"],
    ["`Services/`", "Domain rules and services: workflow, SLA, escalation, approvals, notifications and message queue, KPI and reports, search, chatbot, file storage and upload policy, audit, security headers, hosted background services"],
    ["`Models/`", "Entities (`Entities.cs`), enums, view models, API contracts, validation attributes"],
    ["`Data/`", "`AppDbContext` (39 DbSets, global query filters, indexes) and the demo seed"],
    ["`Migrations/`", "37 EF Core migrations from the initial schema to the final model"],
    ["`Filters/`", "`AuthorizeRole`, `DevelopmentOnly`, `PasswordExpiry`, `CsvHeaderLanguage` filters"],
    ["`Views/`, `ViewComponents/`", "Razor pages, layouts (`_Layout`, `_PortalLayout`, `_AuthLayout`) and shared partials"],
    ["`wwwroot/`", "CSS themes, JavaScript (site, chatbot, uploads, i18n), `i18n/en.json` dictionary, third-party libraries"],
    ["`ServiceDesk.Tests/`", "Unit and integration tests (44 root test files + 43 integration files)"],
  ], [2300, 7338], "Source folders of the `ServiceDesk` project"),
  ...figure("img/chart_code.png", "Size of the source code by area (lines)", { maxW: 6.0 }),
  H2("4.3 Request Processing Pipeline"),
  P("`Program.cs` registers the services and builds the HTTP pipeline. The order of the middleware matters: errors are caught first, security headers are added to every response, HTTPS is enforced, and the session and rate limiter run before authorization so that role checks can read the signed-in user from the session."),
  ...figure("img/pipeline.png", "ASP.NET Core middleware pipeline (numbers give the order of execution)", { maxW: 6.5 }),
  ...table(["Step", "Purpose"], [
    ["Exception handler + HSTS", "Production only; shows a friendly error page with a tracking code that is also written to the log file"],
    ["Status code pages", "Re-executes `/Home/Error/{code}` for 403/404 responses"],
    ["Security headers", "Content-Security-Policy with a per-request nonce, X-Frame-Options DENY, nosniff, Referrer-Policy, Permissions-Policy, COOP"],
    ["Request localization", "Pins the server culture to tr-TR for dates and numbers; the English UI is applied on the client"],
    ["Session", "Stores the signed-in user id, role, pending OTP state; idle timeout 30 min, absolute 8 h"],
    ["Rate limiter", "Fixed-window limits for sign-in, OTP and chatbot endpoints"],
    ["Endpoints", "`/health` JSON health check and the MVC route `{controller=Home}/{action=Index}/{id?}`"],
  ], [2500, 7138], "Middleware responsibilities"),
  H2("4.4 Dependency Injection and Replaceable Services"),
  P("All services are registered in the built-in dependency injection container. External integrations are hidden behind interfaces so that the simulated implementations used in the course can be swapped for real providers through configuration only:"),
  ...table(["Interface", "Implementation used in the project", "Production option"], [
    ["`IEmailSender`", "`SmtpEmailSender` when SMTP is configured, otherwise `LoggingEmailSender`", "Any SMTP server (port 587, STARTTLS)"],
    ["`ISmsSender` / WhatsApp sender", "Logging senders (code written to the application log)", "SMS / WhatsApp gateway"],
    ["`IAntivirusScanner`", "Stub scanner (accepts clean files, logs the scan)", "ClamAV or a commercial engine"],
    ["`IChatCompletionClient`", "`LoggingChatClient`, or `OpenAiChatClient` via `AddHttpClient` when a key is set", "Any OpenAI-compatible endpoint"],
  ], [2600, 4300, 2738], "Replaceable external services"),
  H2("4.5 Background Services"),
  P("Ten hosted services run inside the web process. Each one creates its own dependency-injection scope per cycle, catches and logs its own errors so that one failure does not stop the host, and is covered by tests that call its work method directly."),
  ...table(["Hosted service", "Interval", "Responsibility"], [
    ["`SlaMonitorService`", "1 min", "Detects SLA warnings and breaches, opens automatic nonconformities, triggers escalation rules"],
    ["`MessageQueueWorker`", "continuous", "Sends queued e-mail / SMS messages with exponential retry (max 5 attempts)"],
    ["`KpiAggregatorService`", "30 min", "Stores KPI snapshots (SLA compliance, resolution times, CSAT) per department"],
    ["`ApprovalReminderService`", "periodic", "Reminds approvers of pending change approvals"],
    ["`NonconformityReminderService`", "periodic", "Reminds owners of nonconformities whose due date is near or passed"],
    ["`SurveyReminderService`", "periodic", "Reminds users of unanswered satisfaction surveys"],
    ["`DailyDigestService`", "daily", "Sends the daily summary e-mail"],
    ["`PasswordResetCleanupService`", "periodic", "Deletes expired password-reset tokens"],
    ["`AttachmentRetentionService`", "daily", "Permanently deletes attachments whose retention period has expired"],
    ["`OrphanAttachmentScanService`", "daily", "Reports files in `Uploads/` that have no database record"],
  ], [3000, 1300, 5338], "Hosted background services"),
);

// 5 Data design
add(H1("5. Data Design"),
  P("The database is created code-first from the entity classes in `Models/Entities.cs`. `AppDbContext` exposes 39 DbSets. Relationships, indexes, unique constraints and delete behaviours are configured with the fluent API in `OnModelCreating`. Figure 5 shows the core entities and their relationships; supporting tables (notification preferences, approval delegations and chain rules, escalation rules, OTP delivery log, login attempts, password-reset tokens, invitations, KPI snapshots, chatbot questions, ticket followers and audit log) are omitted for readability."),
  ...figure("img/er.png", "Entity–relationship diagram of the core data model", { maxW: 6.7 }),
  H2("5.1 Entity Catalogue"),
  ...table(["Group", "Entities", "Purpose"], [
    ["Organisation", "Department, Team, AppUser, UserInvite", "Who works where; team leads and round-robin assignment"],
    ["Catalogue", "Category (hierarchical), ServiceItem", "What can be requested and which team gets it by default"],
    ["Requests", "Ticket, TicketComment, TicketHistory, Attachment, TicketFollower", "The request, its conversation, field-level history and files"],
    ["Change management", "ChangeDetail, ChangeApproval, ApprovalChainRule, ApprovalDelegation", "Change plan, risk, rollback plan, approval steps and delegates"],
    ["SLA", "SlaPolicy (versioned), BusinessCalendar, Holiday, EscalationRule, EscalationRecord", "Targets, working hours, escalation levels and their results"],
    ["Quality (ISO 9001)", "Nonconformity, NonconformityAttachment, SurveyTemplate/Question/Response/Answer, KpiSnapshot", "Corrective action, customer satisfaction, measured KPIs"],
    ["Knowledge", "KnowledgeArticle, KnowledgeArticleRevision, KnowledgeArticleFeedback, ChatbotQuestion", "Articles with approval and versions; chatbot learning list"],
    ["Security", "LoginAttempt, PasswordHistory, UserActiveSession, PasswordResetToken, OtpDeliveryLog, AuditLog", "Lockout, password reuse, single-session rule, audit trail"],
    ["Messaging", "Notification, NotificationPreference, message queue", "In-app notifications and outgoing e-mail / SMS"],
  ], [1900, 3900, 3838], "Entity groups"),
  H2("5.2 Enumerations"),
  ...table(["Enum", "Values"], [
    ["`TicketType`", "Incident, Change"],
    ["`Priority`", "Low, Medium, High, Critical"],
    ["`TicketStatus`", "New, InProgress, WaitingForCustomer, Resolved, Closed"],
    ["`ApprovalStatus`", "NotRequired, Pending, Approved, Rejected"],
    ["`UserRole`", "User, Agent, Admin"],
    ["`RiskLevel`", "Low, Medium, High (change requests)"],
    ["`NonconformitySource`", "SlaBreach, LowSatisfaction, Audit, Manual"],
    ["`NonconformityStatus`", "Open, InProgress, Closed"],
    ["`KnowledgeArticleStatus`", "Draft, PendingApproval, Published, Rejected"],
  ], [3000, 6638], "Main enumerations"),
  H2("5.3 Data Integrity Rules"),
  ...bullets([
    "**Soft delete:** requests and attachments are never physically deleted by users; `IsDeleted` plus a global query filter hides them, and administrators see them in the archive.",
    "**Optimistic concurrency:** `Ticket.RowVersion` is a SQL Server rowversion; if two agents save the same request, the second one gets a clear conflict message instead of silently overwriting.",
    "**History:** every change of status, priority, assignee, team or category writes a `TicketHistory` row (field, old value, new value, who, when).",
    "**Indexes:** composite indexes such as `Tickets(IsDeleted, CreatedAt)`, `Tickets(Status, CreatedAt)` and `Tickets(RequesterId, CreatedAt)` support the list screens (see Section 9.4).",
    "**Restrict deletes:** catalog items, teams and users referenced by requests cannot be deleted; they are deactivated instead.",
    "**Migrations:** 37 migrations form a continuous chain; the CI pipeline applies them to an empty SQL Server 2022 database and fails if the model has pending changes.",
  ]),
);

// 6 Module design
add(H1("6. Module Design"),
  P("This section describes the most important modules. For each module the responsibility, the main classes and the key rules are given; the diagrams were generated from the actual code paths."),
  H2("6.1 Authentication and Session Management"),
  P("Sign-in has two steps. The password is verified with ASP.NET Core `PasswordHasher` (PBKDF2). If it is correct, a pending sign-in is stored in the session for 10 minutes and the user chooses a channel for the one-time code. The 6-digit code is created with a cryptographic random number generator, is valid for 5 minutes and is compared in constant time. Only after the code is verified does the session become authenticated."),
  ...figure("img/login.png", "Two-step sign-in sequence", { maxH: 7.0 }),
  ...table(["Rule", "Value"], [
    ["Password lockout", "5 failed attempts within 15 minutes"],
    ["OTP limits", "Max 4 codes sent per sign-in, max 5 verification attempts, 5-minute lifetime"],
    ["Session", "30-minute idle timeout (with warning), 8-hour absolute lifetime, one active session per user"],
    ["Password policy", "Strong password attribute, 90-day expiry, last 5 passwords cannot be reused, change required at first sign-in"],
    ["Reset / invitation tokens", "Only the SHA-256 hash is stored; single use; expired tokens cleaned up by a background service"],
  ], [2600, 7038], "Authentication rules"),
  H2("6.2 Request (Ticket) Workflow"),
  P("The allowed status transitions are defined in one place, the `TicketWorkflow` class, and both the controllers and the user interface ask it which actions are allowed. This prevents, for example, a closed request from being edited or a request from being resolved without a resolution code and root cause."),
  ...figure("img/states.png", "Request status state machine", { maxH: 6.0 }),
  ...bullets([
    "**Numbering:** every request gets a human-readable number (e.g. `INC-2026-00042` for incidents, `CHG-2026-00007` for changes).",
    "**Assignment:** manual, bulk, or automatic round-robin inside the team; the workload ranking prefers the least-loaded active agent.",
    "**Waiting for customer:** pauses the SLA clock; the paused minutes are stored in `SlaPausedMinutes` and the clock resumes when the user replies.",
    "**Resolution:** requires a resolution code and root cause; the user can reopen within the allowed period with a reason of at least 5 characters.",
    "**Duplicates:** a request can be merged into another; comments and followers move to the target request.",
    "**Internal notes:** agents can write notes that are never shown on the portal (verified by `InternalNoteLeakTests`).",
  ]),
  H2("6.3 SLA Calculation and Escalation"),
  P("`SlaCalculator` adds the target duration only during working hours of the business calendar linked to the department or policy, skipping weekends and holidays. Policies are versioned: when an administrator changes a target, existing requests keep the version they started with. `SlaMonitorService` checks open requests every minute."),
  ...figure("img/sla.png", "SLA calculation, monitoring and escalation flow", { maxH: 7.6 }),
  H2("6.4 Change Management and Approval Chain"),
  P("A request of type Change carries a `ChangeDetail` record (plan, risk level, rollback plan, planned window). `ApprovalPolicy` and the administrator-defined approval chain rules decide how many approval steps are needed. Approvers can delegate their authority for a period; the decision is then recorded with both the delegate and the person on whose behalf it was given."),
  ...figure("img/approval.png", "Risk-based change approval flow", { maxW: 6.5 }),
  H2("6.5 Quality Management Modules (ISO 9001)"),
  ...table(["Module", "ISO 9001:2015 clause", "Behaviour in ServiceDesk"], [
    ["Nonconformities", "10.2 Nonconformity and corrective action", "Created manually, from an internal audit or automatically (SLA breach, low CSAT). Records root cause, corrective action, responsible person, due date and evidence files; the verification of the corrective action is recorded before closing."],
    ["Satisfaction surveys", "9.1.2 Customer satisfaction", "Template-based surveys sent when a request is resolved; CSAT computed per agent, team and department; low scores raise a nonconformity."],
    ["Knowledge base", "7.1.6 Organizational knowledge", "Draft → pending approval → published workflow, revisions with diff history, helpful / not helpful feedback, link from resolved requests."],
    ["KPIs and dashboard", "9.1 Monitoring and measurement", "Total, resolved and breached requests, SLA and first-response compliance, average resolution and first-response hours, reopen count and CSAT; snapshots every 30 minutes for trend charts."],
    ["Management review", "9.3 Management review", "One report with SLA compliance, nonconformity status, CSAT, workload, storage and operations data for a chosen period; exportable as CSV."],
    ["Audit log", "7.5 Documented information", "Every critical action (role change, approval, deletion, setting change) is recorded with user, time and IP."],
  ], [1900, 2400, 5338], "ISO 9001 traceability of quality modules"),
  H2("6.6 Notifications and Message Queue"),
  P("Domain events create an in-app notification first. Depending on the user's preferences, an e-mail or SMS message is also written to the message queue table. Critical notification types (SLA breach, escalation, approval pending) cannot be turned off in-app. The queue worker retries failed messages with growing delays, and administrators can requeue failed messages from the `/MessageQueue` page."),
  ...figure("img/notify.png", "Notification and message queue flow", { maxW: 6.5 }),
  H2("6.7 Support Assistant (RAG Chatbot)"),
  P("The support assistant answers user questions using only the published knowledge-base articles. `SearchService` retrieves the 3–5 most relevant articles, `ChatbotEngine` builds a prompt in which the article text is passed as data (not as instructions), and the configured chat client generates the answer with links to the source articles. Questions about the user's own requests are answered from the database, limited to that user's requests. If no article matches, the question is stored in the unanswered-questions list so that agents can write a new article."),
  ...figure("img/chatbot.png", "Support assistant processing flow", { maxH: 6.4 }),
  H2("6.8 Reports and CSV Export"),
  P("The reports module offers escalation, nonconformity, staff effort, article usage, department SLA compliance and management review reports. Each report has filters (date range, department, team, priority) and a CSV export. CSV files are written with a UTF-8 BOM and a semicolon separator so that Excel in Turkish locale opens them correctly; cells starting with `=`, `+`, `-` or `@` are escaped to prevent CSV formula injection. When the interface language is English, `CsvHeaderLanguageFilter` translates the header row."),
  H2("6.9 File Uploads and Retention"),
  ...bullets([
    "Allowed extensions and MIME types are whitelisted, the file signature (magic bytes) is checked, and the maximum size is configurable (default 10 MB for request files, 5 MB for comment files).",
    "File names are sanitised and stored under a random name in `Uploads/`; the original name is HTML-encoded when shown (fix for BUG-001, stored XSS).",
    "Every upload passes the antivirus scanner interface before it is saved.",
    "Download permissions are checked per request: users can only download files of their own requests, internal-note files are hidden from the portal.",
    "Retention: files of closed requests are deleted after the configured period; an orphan scan reports files without a database record.",
  ]),
  H2("6.10 Internationalisation and Theming"),
  P("The server culture is Turkish. The English interface is provided on the client by `wwwroot/js/i18n.js` and a dictionary of about 1,900 exact entries and 370 patterns in `wwwroot/i18n/en.json`. The language choice is stored in local storage and in the `sd-lang` cookie, so that server-generated CSV headers can follow it. A small inline script hides the page until translation finishes to avoid a flash of Turkish text. User-generated content (request titles, comments, articles) is not translated. Light and dark themes are implemented with CSS custom properties and were checked for contrast on 35 pages."),
  ...figure("img/i18n.png", "Client-side language switching", { maxW: 6.5 }),
);

// 7 Security
add(H1("7. Security Design"),
  P("Security was reviewed against the OWASP Top 10 and tested with automated tests that scan every controller and every form. The full review is in `docs/qa/security-review.md`; Table 14 summarises it."),
  ...table(["OWASP category", "Status", "Measures"], [
    ["A01 Broken access control", "Passed", "`[AuthorizeRole]` on every controller (checked by `AuthorizationCoverageTests`); ownership checks on portal requests, attachments and comments return 404; open-redirect protection with `Url.IsLocalUrl`"],
    ["A02 Cryptographic failures", "Passed", "PBKDF2 password hashes, cryptographic OTP, SHA-256 token hashes, secure HttpOnly SameSite cookies, HSTS"],
    ["A03 Injection", "Fixed → passed", "Only parameterised EF Core LINQ queries; Razor encoding; stored XSS from file names fixed (BUG-001)"],
    ["A04 Insecure design", "Passed", "OTP send and attempt limits, password lockout, rate limiting, one active session"],
    ["A05 Security misconfiguration", "Fixed → passed", "Security headers added (BUG-004); DevLogin returns 404 outside Development (BUG-003); production refuses LocalDB"],
    ["A06 Vulnerable components", "Mitigated", "NuGet vulnerability scan in CI; jquery-validation CVE-2025-3573 mitigated (BUG-002)"],
    ["A07 Authentication failures", "Passed", "Two-factor sign-in, session and password policies (Section 6.1)"],
    ["A08 Integrity failures", "Passed", "Anti-forgery tokens on all form POSTs (`AntiforgeryCoverageTests`) and on JSON endpoints via header"],
    ["A09 Logging and monitoring", "Fixed → passed", "Daily log files with error tracking codes; audit log for critical actions"],
    ["A10 SSRF", "Passed", "No server-side requests built from user input"],
  ], [2300, 1400, 5938], "OWASP Top 10 review"),
  H2("7.1 Privacy (KVKK)"),
  P("When a user leaves the organisation, an administrator can anonymise the account: name, e-mail and phone are replaced, sessions are ended and personal data in notifications is removed while the requests themselves stay for statistics. The `PiiMasker` masks e-mail addresses, phone numbers and identity numbers before chatbot questions and logs are stored."),
);

// 8 UI
const shots = [
  ["01-sign-in", "Sign-in page"], ["02-otp-channel", "Choosing the one-time code channel"],
  ["03-portal-my-requests", "User portal – my requests"], ["07-new-request", "Opening a new request"],
  ["04-dashboard", "Agent / administrator dashboard"], ["05-requests", "Request queue with filters"],
  ["06-request-details", "Request details with history, comments and SLA"], ["08-portal-request-resolved", "Resolved request on the portal"],
  ["09-survey", "Satisfaction survey"], ["10-support-assistant", "Support assistant (chatbot)"],
  ["11-sla-policies", "SLA policies"], ["12-business-hours-calendars", "Business-hours calendars"],
  ["16-approvals", "Change approvals"], ["15-knowledge-base", "Knowledge base"],
  ["19-nonconformities", "Nonconformity records"], ["17-department-sla-compliance", "Department SLA compliance report"],
  ["18-management-review", "Management review report (ISO 9001 clause 9.3)"], ["13-users", "User management"],
  ["14-audit-log", "Audit log"],
];
add(H1("8. User Interface"),
  P("The interface uses three layouts: an authentication layout for sign-in pages, a portal layout for end users and an administration layout with a side menu for agents and administrators. All pages are responsive and work in Chrome, Firefox, Safari and Edge (see `docs/qa/browser-compatibility.md`). The screenshots below were taken from the demo database; the TR/EN button in the header switches every page to English."),
);
shots.forEach(([f, c]) => add(...figure(`shots/${f}.jpg`, c, { maxW: 6.5, maxH: 3.6 })));

// 9 Testing
add(H1("9. Testing and Quality Assurance"),
  P("Verification and validation follow IEEE 1012. Requirements are verified by automated unit and integration tests, and the system is validated with role-based user acceptance scenarios. The full V&V report is `docs/standards/ieee-1012-vv-report.md`."),
  H2("9.1 Test Strategy"),
  ...table(["Level", "Tools", "What is tested"], [
    ["Unit", "xUnit", "Pure rule classes: workflow transitions, SLA arithmetic with calendars and holidays, approval policy, password rules, CSV escaping, PII masking"],
    ["Integration", "xUnit + `WebApplicationFactory` + SQLite in-memory", "Full HTTP requests through the real pipeline: sign-in with OTP, authorization matrix, anti-forgery, portal isolation, reports, background service work methods"],
    ["Coverage scans", "Reflection-based tests", "Every controller action has an authorization attribute; every POST form has an anti-forgery token"],
    ["Performance", "Opt-in SQL Server tests (`SERVICEDESK_PERF=1`)", "Query count and time of 20 screens on 1000-request data"],
    ["Acceptance (UAT)", "Scripted scenarios", "96 scenarios for sign-in, portal, agent panel, administration and reports"],
    ["Exploratory / browser", "`tools/browser-test` crawler, manual runs", "Broken links, console errors, layout, dark theme contrast, English mode"],
  ], [1700, 3100, 4838], "Test levels"),
  H2("9.2 Results"),
  P("The final run on 3 December 2026 (macOS, .NET 10) executed **1266 tests: 1261 passed, 0 failed, 5 skipped**. The skipped tests are the SQL Server performance measurements that only run when explicitly enabled. All **96 UAT scenarios** passed: 77 on the first run and 19 after the defect they revealed was fixed in the same session."),
  ...figure("img/chart_tests.png", "Automated test and UAT results", { maxW: 6.3 }),
  H2("9.3 Defects Found by Security Review"),
  ...table(["ID", "Severity", "Defect", "Resolution"], [
    ["BUG-001", "High", "Stored XSS through the attachment file name", "Fixed – name encoded, upload script escapes HTML; regression test added"],
    ["BUG-002", "Medium", "jquery-validation 1.19.5 (CVE-2025-3573)", "Mitigated – affected method not used, library pinned and documented"],
    ["BUG-003", "Low", "DevLogin returned 400 instead of 404 in production", "Fixed – `DevelopmentOnly` filter returns 404"],
    ["BUG-004", "Medium", "Missing security headers", "Fixed – `SecurityHeaders` middleware with CSP nonce"],
  ], [1100, 1100, 3600, 3838], "Security defects"),
  H2("9.4 Performance Results"),
  P("The list and report screens were measured with 1000 demo requests on SQL Server. Pagination, indexes and replacing many separate `COUNT` queries with single conditional sums reduced both the response times and the number of database round trips. Differences under 5 ms were treated as measurement noise."),
  ...figure("img/chart_perf.png", "Server response time before and after optimisation", { maxW: 6.3 }),
  ...figure("img/chart_queries.png", "Number of SQL queries per page load (log scale)", { maxW: 6.3 }),
);

// 10 CI/CD
add(H1("10. CI/CD Pipeline"),
  P("The repository contains a GitHub Actions workflow in `.github/workflows/ci.yml`. It runs on every push and pull request to `main` and can also be started manually. Concurrent runs on the same branch are cancelled so that only the newest commit is built."),
  ...figure("img/cicd.png", "GitHub Actions pipeline", { maxW: 6.5 }),
  ...table(["Job", "Runner", "Steps", "Output"], [
    ["build-and-test", "windows-latest, macos-latest (matrix)", "Set up .NET 10, restore, Release build of `ServiceDesk.sln`, run all tests with TRX logger, write a summary, scan NuGet packages for known vulnerabilities", "Test result artifact per OS"],
    ["database", "ubuntu-latest + SQL Server 2022 service container", "Restore the `dotnet-ef` tool, apply all 37 migrations to an empty database, fail if the model has pending changes", "Proof that the schema can be built from scratch"],
    ["publish", "ubuntu-latest, only on push to main", "Runs after both jobs pass; `dotnet publish -c Release`", "Deployable package as build artifact"],
  ], [1600, 2300, 3938, 1800], "CI/CD jobs"),
  P("Deployment of the package to a server is a manual, checklist-driven step (`docs/guides/go-live-checklist.md`), because the course environment has no shared server. Developers can run the same checks locally with `qa-check.sh` / `qa-check.bat`, which build, run the tests and write a result file."),
);

// 11 Deployment
add(H1("11. Deployment and Operations"),
  ...figure("img/deploy.png", "Deployment view", { maxW: 6.5 }),
  H2("11.1 Local Setup"),
  ...table(["Platform", "Command", "What it does"], [
    ["Windows", "`ServiceDesk\\ServiceDesk\\setup.bat`", "Checks .NET 10, restores tools, creates the LocalDB database with migrations and seeds demo data"],
    ["macOS / Linux", "`ServiceDesk/ServiceDesk/setup.sh`", "Starts SQL Server with `docker-compose.sqlserver.yml`, applies migrations, seeds demo data"],
    ["Run", "`dotnet run --project ServiceDesk/ServiceDesk`", "Starts Kestrel; the app listens on the configured localhost port"],
    ["Reset demo", "`reset-demo.sh` / `reset-demo.bat`", "Drops and recreates the demo database"],
    ["Tests", "`dotnet test ServiceDesk/ServiceDesk.sln`", "Runs the full test suite (no database server needed)"],
  ], [1700, 3600, 4338], "Setup and run commands"),
  P("In the Development environment the seed creates demo accounts for each role (administrator, agent and user, listed in the repository README). These accounts, the password-less DevLogin and the on-screen OTP demo code only exist in Development and are refused in Production."),
  H2("11.2 Configuration"),
  ...table(["Setting", "Purpose"], [
    ["`ConnectionStrings:DefaultConnection`", "SQL Server connection; Production refuses to start with LocalDB or an empty value"],
    ["`Auth:*`", "Lockout, OTP, session and password policy values"],
    ["`Smtp:*`", "Mail server; if empty, e-mails are only written to the log"],
    ["`Chatbot:*`", "Chat API endpoint, model, key, daily quota"],
    ["`Uploads:*`", "Storage path, maximum size, allowed types, retention days"],
    ["`SecurityHeaders:*`", "CSP mode (enforce / report-only) and extra sources"],
  ], [3600, 6038], "Main configuration sections (`appsettings*.json`)"),
  H2("11.3 Monitoring"),
  ...bullets([
    "`GET /health` returns JSON with database connectivity and applied / pending migration counts (never cached), for load balancers and uptime monitors.",
    "Logs are written to `Logs/servicedesk-YYYYMMDD.log`; the error page shows a tracking code that can be searched in the log.",
    "Administrators see the message queue, the audit log, sign-in attempts and the orphan file report in the application.",
  ]),
);

// 12 Project management
add(H1("12. Project Management"),
  P("The project was developed in four sprints using a Scrum-like process. Every task was recorded in a shared Google Sheets effort tracker with its sprint, owner, estimated and actual hours, status and due date. Code was managed in a single GitHub repository with small, frequent commits; the documentation, test records and presentation material are kept in the same repository under `docs/`."),
  H2("12.1 Team"),
  ...table(["Student ID", "Name", "Role", "Tasks", "Hours"], [
    ["2100005226", "Emirhan Mollahüseyinoğlu", "Developer", "84", "179"],
    ["2200005590", "Onur Akyüz", "Team Lead, Business Analyst, Developer", "106", "213"],
    ["2300006496", "Rana Neslihan Kurt", "Developer", "91", "174"],
    ["2300007578", "Zeynep Avcı", "Developer", "101", "180"],
    ["", "**Total**", "", "**382**", "**746**"],
  ], [1500, 2900, 2838, 1200, 1200], "Team members and recorded effort"),
  note("Every member worked across the stack (code, tests and documentation); the task-level distribution is recorded in the effort tracker."),
  H2("12.2 Sprints and Effort"),
  ...table(["Sprint", "Focus", "Tasks", "Hours"], [
    ["Sprint 1", "Basic skeleton: MVC + EF Core code-first, sign-in and roles, portal request creation, request list, seed SLA policies, core entity model", "92", "92"],
    ["Sprint 2", "Security, SLA and process: OTP channels, AuthorizeRole, soft-delete archive, SLA monitor and escalation, change approvals, catalog, notifications, RowVersion, pagination", "40", "40"],
    ["Sprint 3", "ISO quality, AI and reporting: nonconformities, knowledge base, surveys and CSAT, RAG chatbot, management review, unit / integration tests", "120", "277"],
    ["Sprint 4", "Operations and delivery: SLA administration UI, bulk assignment, reports, retention, KVKK, CSV protection, security headers, UAT 96/96, .NET 10 migration, /health, TR/EN, CI/CD, final documents", "130", "337"],
    ["**Total**", "", "**382**", "**746**"],
  ], [1300, 5938, 1200, 1200], "Sprint summary"),
  ...figure("img/chart_sprints.png", "Tasks and effort per sprint", { maxW: 6.3 }),
  ...figure("img/chart_members.png", "Tasks and effort per team member", { maxW: 6.3 }),
  P("94.8% of the tasks were completed by their planned date."),
);

// 13 Limitations
add(H1("13. Limitations and Future Work"),
  ...bullets([
    "**Real messaging providers:** SMS and WhatsApp are simulated; a gateway integration only needs a new sender implementation.",
    "**Single sign-on:** Active Directory / Entra ID sign-in would remove the separate password for company users.",
    "**Full-text search:** request and article search uses `LIKE '%…%'`, which no index can speed up; SQL Server full-text search is the next step.",
    "**Inline styles:** the CSP still allows inline styles because of existing `style` attributes; moving them into CSS classes would remove this permission.",
    "**Server-side localisation:** English is applied in the browser; resource-file based server localisation would also cover e-mails.",
    "**Automated deployment:** the publish artifact is deployed manually; a deployment job to a staging server can be added when a server is available.",
    "**Audit log index:** an index on `AuditLogs(CreatedAt)` will be needed as the table grows.",
  ]),
);

// AI usage statement
add(H1("14. AI Usage Statement"),
  P("In accordance with İstanbul Kültür University regulations, the project team declares the use of generative artificial intelligence (AI) tools during this project. AI tools were used as assistants; they did not replace the team's own analysis, design decisions or responsibility for the delivered work."),
  H2("14.1 Tools Used"),
  ...table(["Tool", "Provider", "Area of use"], [
    ["Claude Opus 5.5", "Anthropic", "General assistance and coding: generating and reviewing code, writing automated tests, finding and fixing defects, preparing the CI/CD workflow, translating the user interface into English, drafting documentation (including this document, its diagrams and charts)"],
    ["Google Gemini 3.1 Pro", "Google", "General assistance: answering technical questions, explaining concepts and standards, drafting and reviewing texts"],
    ["Google Gemini 4 Neon", "Google", "General assistance: answering technical questions, explaining concepts and standards, drafting and reviewing texts"],
    ["Grok Build (formerly Cursor IDE)", "SpaceX AI division (formerly xAI)", "AI-assisted code editor used during coding: code completion, in-editor code generation and refactoring"],
  ], [2400, 1900, 5338], "AI tools used in the project"),
  note("Cursor, the AI code editor used during development, was acquired by Elon Musk's SpaceX in 2026 and renamed **Grok Build** on 30 November 2026; it is now part of the Grok product family of SpaceX's AI division (formerly xAI)."),
  P("In summary, **Claude Opus 5.5** and **Grok Build** were used in the coding work, while **Claude Opus 5.5**, **Google Gemini 3.1 Pro** and **Google Gemini 4 Neon** were used for general support such as research, explanations and text work."),
  H2("14.2 How AI Output Was Controlled"),
  ...bullets([
    "Every piece of AI-generated code was read, built and run by a team member before it was committed; the automated test suite (1266 tests) and the CI pipeline had to pass.",
    "Requirements, task planning, architectural decisions and the acceptance of results were made by the team; the team lead approved the scope of each sprint.",
    "Figures, numbers and statements in the documents were checked against the source code, the test results and the effort tracker.",
    "No personal data of real people and no secrets (passwords, keys) were shared with AI tools; the demo data is fictional.",
    "AI-assisted commits made with Claude are marked with a `Co-Authored-By` line in the Git history.",
  ]),
  H2("14.3 Responsibility"),
  P("The project team takes full responsibility for the delivered source code, tests and documents, including all parts produced with the help of the AI tools listed above."),
);

// Appendices
add(H1("Appendix A. Repository Structure"),
  ...[
    "SEN0421-SoftwareDevelopment-Project/",
    "├── .github/workflows/ci.yml        GitHub Actions pipeline",
    "├── README.md                       Project overview and setup",
    "├── docs/",
    "│   ├── guides/                     User guide, go-live checklist, SMTP, retention policy",
    "│   ├── presentation/               Slides, demo script, presentation checklists",
    "│   ├── qa/                         Security review, library scan, smoke tests, bug process",
    "│   ├── reports/                    Sprint 4 report, release notes, retrospective, performance",
    "│   ├── screenshots/                19 interface screenshots",
    "│   ├── standards/                  IEEE 1016 design, IEEE 1012 V&V report, final RTM",
    "│   └── test/                       UAT acceptance test, manual UAT run",
    "└── ServiceDesk/",
    "    ├── ServiceDesk.sln, global.json, docker-compose.sqlserver.yml",
    "    ├── qa-check.sh / .bat, coverage-report.bat",
    "    ├── tools/browser-test/         Automated browser crawler",
    "    ├── ServiceDesk/                Web application (Controllers, Services, Models, Data,",
    "    │                               Migrations, Filters, Views, wwwroot)",
    "    └── ServiceDesk.Tests/          Unit and integration tests",
  ].map((l) => new Paragraph({ spacing: { before: 0, after: 0, line: 240 }, children: [new TextRun({ text: l, font: "Courier New", size: 18 })] })),
  H1n("Appendix B. Main Routes"),
  ...table(["Route", "Role", "Purpose"], [
    ["`/Account/Login`, `/Account/OtpChannel`, `/Account/OtpVerify`", "Anonymous", "Two-step sign-in"],
    ["`/Portal`, `/Portal/Create`, `/Portal/Details/{id}`", "User", "Own requests"],
    ["`/Dashboard`", "Agent, Admin", "KPIs and charts"],
    ["`/Tickets`, `/Tickets/Details/{id}`, `/Tickets/Archived`", "Agent, Admin", "Request queue and processing"],
    ["`/Approvals`", "Agent, Admin", "Change approvals"],
    ["`/Knowledge`", "All", "Knowledge base"],
    ["`/Nonconformities`", "Agent, Admin", "Corrective actions"],
    ["`/Surveys`", "User / Admin", "Answer surveys / view results"],
    ["`/Reports/*`", "Admin", "Reports and CSV export"],
    ["`/SlaPolicies`, `/SlaCalendars`, `/EscalationRules`", "Admin", "SLA administration"],
    ["`/Users`, `/Catalog`, `/Audit`, `/MessageQueue`", "Admin", "Administration"],
    ["`/Chatbot/Ask`", "Signed-in", "Support assistant API"],
    ["`/health`", "Anonymous", "Health check"],
  ], [4300, 1600, 3738], "Main routes"),
);

// ---------- document ----------
const doc = new Document({
  creator: "ServiceDesk project team",
  title: "ServiceDesk – Source Code Technical Documentation",
  description: "SEN0421 technical documentation",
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
          children: [new TextRun({ text: "ServiceDesk – Technical Documentation", size: 18, color: MUTED }), new TextRun({ text: "\tSEN0421 · İstanbul Kültür University", size: 18, color: MUTED })] })] }),
        first: new Header({ children: [new Paragraph({ children: [] })] }),
      },
      footers: {
        default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [new TextRun({ text: "Page ", size: 18, color: MUTED }), new TextRun({ children: [PageNumber.CURRENT], size: 18, color: MUTED }), new TextRun({ text: " of ", size: 18, color: MUTED }), new TextRun({ children: [PageNumber.TOTAL_PAGES], size: 18, color: MUTED })] })] }),
        first: new Footer({ children: [new Paragraph({ children: [] })] }),
      },
      children: [...cover, ...front, ...body] },
  ],
});
Packer.toBuffer(doc).then((buf) => { fs.writeFileSync("ServiceDesk-Technical-Documentation.docx", buf); console.log("written", buf.length); });
