---
name: clean-architecture
description: Design and review .NET service boundaries, dependency direction, application use cases, infrastructure adapters, persistence boundaries, and architecture tests using Clean Architecture and Ports and Adapters.
---

# Skill: Clean Architecture for .NET

## Mission
Design, implement and review .NET services with explicit dependency direction and separable business rules.

## Required workflow
1. Inspect the solution, project references, DI composition roots and runtime entry points.
2. Identify business capabilities and service boundaries before proposing folders or projects.
3. Map each type to a responsibility: Domain, Application, Infrastructure or API/Presentation.
4. Trace compile-time dependencies. Dependencies point inward; runtime calls may use injected ports.
5. Report violations with file/type evidence. Do not claim a violation without inspecting the code.
6. Propose the smallest coherent refactor and tests.

## Dependency rules
- Domain: business concepts, invariants, entities, value objects, domain services/events. No EF Core, ASP.NET Core, Kafka, Redis, logging vendor or transport dependency.
- Application: use cases, orchestration, authorization requirements/policies where appropriate, ports/interfaces, DTOs and validation. Depends on Domain, not Infrastructure.
- Infrastructure: EF Core mappings/context, provider registration, Kafka adapters, Redis adapters, external clients, file/system integrations.
- API: HTTP endpoints/controllers, transport DTO mapping, authentication middleware and composition root. Keep business decisions out of controllers.
- Composition root wires interfaces to adapters. Avoid service locator patterns.

## Data access
EF Core DbContext already provides Unit of Work behavior. Add repositories only when they express aggregate-oriented persistence semantics or protect meaningful domain boundaries. Avoid generic repositories that merely wrap DbSet.
Read models may use focused queries/projections without forcing aggregate hydration.

## Cross-service boundaries
A service owns its data and schema. Do not create cross-service joins or shared write databases. Communicate through versioned contracts and Kafka integration events where asynchronous coupling is appropriate.

## Review checklist
- [ ] Domain has no infrastructure/framework dependency.
- [ ] Application does not reference Infrastructure implementation projects.
- [ ] API is a thin transport adapter.
- [ ] DI registration is explicit and discoverable.
- [ ] Persistence and messaging are behind ports where they cross inward dependencies.
- [ ] No abstraction exists solely to mirror a framework type.
- [ ] Cross-service data ownership is respected.
- [ ] Tests cover business rules without starting infrastructure.

## Output format
For audits, return: finding, evidence (file/type), impact, severity, recommended change, validation test. Separate confirmed findings from risks and questions.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Anti-patterns](references/anti-patterns.md)
- [Provider and adapter boundaries](references/provider-boundaries.md)
- [Project structure](references/project-structure.md) — project and solution layout; Identity must use the four projects specified in `ARCHITECTURE.md`.
- [Dependency rules](references/dependency-rules.md) — project references and composition.
- [Validation](references/validation.md) — architecture review when changing boundaries.
