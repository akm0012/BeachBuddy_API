# Conditional zero-cost hosting plan

[Handbook](index.md) · [Architecture](architecture.md) · [Decision register](decisions.md)

**Recommendation as of 12 December 2026** — Keep the Mac mini as the production baseline through discovery and migration. Reassess a cloud move after traffic and reminder requirements are measured. A free web process alone does not establish a free or reliable system. No provider was selected or provisioned.

## Candidate to evaluate first

Azure App Service plus Azure SQL is a low-rewrite experiment because the backend already uses ASP.NET Core and EF’s SQL Server provider. Treat it as a proof of concept. Verify eligibility, region, supported runtime, terms and cost again at decision time.

| Component | Public limits and implication |
|---|---|
| Web host | [App Service Windows F1](https://azure.microsoft.com/en-us/pricing/details/app-service/windows/) lists 60 CPU minutes per day. [Idle unloading](https://learn.microsoft.com/en-us/azure/app-service/configure-common) can occur after 20 minutes without requests. [Always On for reliable scheduling](https://learn.microsoft.com/en-us/azure/app-service/webjobs-create) is outside the free tier. Do not rely on the present hosted timer there. |
| Database | [Azure SQL free tier](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier?view=azuresql) documents 100,000 vCore seconds, 32 GB data and 32 GB backup allowance per database each month. Select the hard pause option if zero spend is mandatory and confirm the resulting downtime is acceptable. Regular dashboard traffic and worker queries can prevent idle savings. |
| Scheduler | A durable SQL schedule still needs execution. Prove a separate scheduler can wake, dispatch, retry and expire work within the agreed delay and cost. If it cannot, keep the service on the Mac or evaluate a hybrid only with explicit acceptance of home dependence. |
| Other costs | Check egress, storage, photos, domain, certificates, logs, backup recovery, secrets, provider quotas, identity and push tooling. Apple distribution is a separate cost decision. [Apple enrollment](https://developer.apple.com/programs/enroll/) lists US$99 per membership year, subject to regional pricing and eligibility. Confirm existing team access. |

## Go or stay on the Mac

1. Baseline the existing system with sanitized counts of requests per hour, active displays, idle gaps, CPU, SQL usage, storage growth, transfer, weather calls, alert bursts and delivery latency. Include peak beach days and overnight idle periods.
2. Model a full billing month. Include cold starts, retries, health probes, migrations and a backup restore. A worker polling every five seconds attempts 17,280 checks a day. Moving that loop to database polling could keep serverless SQL active. Prefer due-time scheduling.
3. Use a separately approved environment with synthetic data to test provider quotas, cold starts, the first request after sleep, private notification timing during idle periods, persistent storage, TLS, database compatibility, observability and restoration. Validate cost controls. An alert is not a spending cap.
4. Require an agreed zero-cost boundary and availability target. Reject any option with unavoidable charges, unreliable due jobs, unacceptable quota outages or no verified restore. Keeping the local host is a valid outcome.
5. If approved later, use environment-specific endpoints and stable DNS, rehearse migration and rollback, reconcile row counts and IDs, pause writers for final sync and ensure only one dispatcher owns reminders. Retain the prior environment until verification and agree how post-cutover writes would be recovered before switching.
