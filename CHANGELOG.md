# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

### Added
- **Customer Contact & Billing Data (`consultorDashboard` import + `#/late-checklist`)**: added `Customers` table with AES-256-GCM encryption for CPF/CNPJ, e-mail and phone (with DDD), plaintext city/state, and contract installment fields (`PaidInstallments`, `NextDueDate`, `InstallmentAmount`, `LastPaymentDate`), displayed in the checklist detail modal.
- **Late Contracts Checklist** (`#/late-checklist`, flag `late_checklist`): per-cycle checklist of Late1–Late3 contracts with contact attempts, multi-responsible assignment, status history and per-consultant stats.
- PowerBI Scraper integration with dynamic user credentials support.
- Centralized `ScrapeResult` model in C# API.
- Automated CSV import trigger upon successful scrape completion.
- Mock testing utility for scraper logic verification.
- **Pending Contract Claim Reconciliation**: Users can now claim contracts that have not yet been imported into the system.
- **Atomic Import Reconciliation**: Automatic assignment of pending claims to users during bulk dashboard imports (Phase 3 reconciliation).


