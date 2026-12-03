# Technical documentation

| File | Content |
|---|---|
| [ServiceDesk-Technical-Documentation.docx](ServiceDesk-Technical-Documentation.docx) | Source code technical documentation (Word, Times New Roman, 44 pages) |
| [ServiceDesk-Technical-Documentation.pdf](ServiceDesk-Technical-Documentation.pdf) | The same document as PDF |
| [diagrams/](diagrams/) | Sources of the figures: Mermaid diagrams (`*.mmd`, theme in `cfg.json`), charts (`charts.py`, matplotlib) and the document generator (`build-docx.js`, docx npm package) |

Contents: introduction and scope, system overview and roles, requirements summary (RTM), layered architecture and middleware pipeline, background services, data design (ER diagram, entities, enums, integrity rules), module designs (sign-in, request workflow, SLA and escalation, change approvals, ISO 9001 modules, notifications, RAG chatbot, reports, uploads, i18n), security (OWASP Top 10), user interface screenshots, testing and QA results, CI/CD pipeline, deployment and operations, project management, limitations, AI usage statement and appendices.

When the Word file is opened, Word asks to update the fields; choose **Yes** so the table of contents gets its page numbers.
