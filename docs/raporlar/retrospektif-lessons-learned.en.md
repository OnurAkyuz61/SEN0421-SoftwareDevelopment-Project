# Retrospective and lessons learned

**Project:** ServiceDesk (SDS-07) · **Sprints:** 1–4  
**Format:** What went well · What was hard · What we learned · Recommendations going forward

---

## What went well

- **An early working vertical slice:** a quick demo with Portal → assignment → SLA; the following sprints were built on top of it.
- **Testing habit:** WebApplicationFactory integration tests automated the UAT rows; closing the 96 scenarios went faster.
- **Tying ISO to the screens:** the cl. 9.3 ManagementReview and the NC flow made the "standard clause" concrete.
- **Configurable stubs:** the Messaging / Scanner / Chatbot provider model left the door open for real integration without going beyond the course scope.
- **Cross-platform setup:** Docker SQL Server + `/health` made the Mac/Windows difference manageable.

## What was hard

- **Simulation vs. real expectations:** presenting SMS/OTP as "working" requires a clear boundary sentence in the presentation.
- **Seed and demo consistency:** a fixed seed and time range are a must for KPI/report data; otherwise there is a risk of empty screens.
- **Security details:** CSP + the inline script ban could have made a late-discovered XSS expensive; the QA week was critical.
- **Scope creep:** Chatbot / Retention / KVKK were valuable but needed prioritization under time pressure.
- **Documentation lag:** the code moved ahead; the documentation load increased in the final week.

## Lessons learned

1. Writing the **endpoint in the Note column** when writing an acceptance scenario makes it easier to turn into an automated test.  
2. If there is soft delete, the **disposal policy** (Retention) should be designed in the same sprint; otherwise disk and KVKK risk builds up.  
3. The "report only" OrphanScan default is right: a false positive deletes a production file.  
4. The role matrix test (`AuthorizationMatrixTests`) catches regressions as the menus multiply.  
5. A **measurement + index decision** document (`performans-raporu.en.md`) makes a performance claim defensible in the presentation.

## Going forward (after the course / productization)

| Priority | Recommendation |
|---|---|
| High | Corporate identity (SSO/AD) |
| High | Real SMS + SMTP operations runbook |
| Medium | ClamAV / Defender scanner adapter |
| Medium | CMDB or inventory integration |
| Low | Full-text KB search; persistent store for the chatbot quota |

## Team note

Roles (analysis, development, QA, presentation) were tracked in the Sheets Task Manager. In the last sprint, with the QA + UAT closure, the rule "a feature is not done until its evidence is done" settled in.

**Overall assessment:** process-focused delivery was successful; deliberate limitations were left transparent.
