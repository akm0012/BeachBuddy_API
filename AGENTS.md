# Beach Buddy API

Read [the handbook](docs/beach-buddy/index.md) and [roadmap](docs/beach-buddy/roadmap.md) before changing behavior. Check [current endpoints](docs/beach-buddy/api-current.md), [messaging](docs/beach-buddy/messaging.md) and [risks](docs/beach-buddy/risks.md) for affected paths. Proposed designs are pending owner review.

- Read [the accepted V1 scope](docs/beach-buddy/decisions/0001-v1-scope.md). Keep one roster of six. Any member can adjust any score and set reminders for anyone. Keep caller and target distinct. The Android tablet needs scoped writes. Preserve the existing Android UV calculation and fixed profile inputs.
- This is the shared .NET backend. Android V3 and the planned SwiftUI client consume its contracts. V2 is a read-only reference.
- Check the working tree first. Keep edits scoped. Never put keys, connection strings, private hosts, device identifiers, personal records or live responses into documentation, tests or logs.
- Starting the current host attempts database migration and starts a timer. Use isolated disposable data and fake integrations for tests. Avoid the live service, SMS, push delivery and destructive routes during development.
- Trace changes through controller, validation, mapping, repository, database and notification side effects. Check both HTTP and legacy SMS paths while they coexist. Preserve compatibility or document an explicit migration.
- Keep the handbook, fixtures and decision register current. Report tests run, limitations, client impact and rollout requirements. Infrastructure changes, external messaging and provider retirement require a separately authorized task.
