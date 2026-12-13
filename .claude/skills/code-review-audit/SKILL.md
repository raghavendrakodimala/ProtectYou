---
name: code-review-audit
description: Perform a Lead Engineer audit on specs or git diffs for coding standards, hardcoded values, stub functions, and spec compliance.
context: fork
allowed-tools: Read, Grep, Glob, Bash
---
# Lead Engineer SDD Audit

Audit the target feature specs and `git diff` against `.claude/rules/` and `design.md`:

1. **Completeness Check:** Flag any `TODO`, `NotImplementedException`, empty catch blocks, or stub functions.
2. **Hardcoded Values:** Flag hardcoded connection strings, URLs, secrets, or magic numbers that belong in `appsettings.json` or Angular `environment.ts`.
3. **Contract Parity:** Verify that C# record/DTO property names and types match Angular TypeScript interfaces verbatim.
4. **Verdict:** Output `APPROVED` if zero blockers exist, or `CHANGES_REQUESTED` with exact `file:line` references and remediation steps.
5. **Spec Compliance:** Ensure that all implemented changes strictly follow the SDD workflow defined in `.claude/rules/sdd-workflow.md`, including adherence to the structure and content of `requirements.md`, `design.md`, and `tasks.md`.
   - Verify that all new or modified endpoints, DTOs, and Angular components are reflected accurately in the corresponding spec files.
   - Check that all tasks in `tasks.md` have been completed and include the required proof commands.
   - Ensure that any changes to the database schema, API contracts, or Angular components are properly documented and justified in the corresponding sections of `design.md`.
   - Verify that all security and authorization considerations are addressed in `design.md` and that no sensitive information is exposed in the codebase.
   - Ensure that any changes to the Angular component tree and signal state management are accurately reflected and documented in `design.md`.
   - Verify that all edge cases and error states are properly handled and documented in `requirements.md` and `design.md`.
   - Ensure that any changes to the Playwright E2E tests are consistent with the implemented feature and accurately reflect the expected user interactions and outcomes.
   - Verify that all new or modified business logic is covered by appropriate unit and integration tests, and that test results are passing.
   - Ensure that any changes to the CI/CD pipeline or build scripts are documented and do not introduce regressions or security vulnerabilities.
   - Verify that all code changes adhere to the Angular frontend standards defined in `.claude/rules/angular-frontend.md`, including the use of standalone components, Angular Signals, native control flow syntax, and strict TypeScript.
   - Ensure that any changes to Angular templates and component logic are consistent with the defined state management patterns and do not introduce anti-patterns or deprecated practices.
   - Verify that all new or modified Angular services, directives, and pipes are properly documented, tested, and adhere to the established coding standards.
   - Ensure that any changes to Angular routing, lazy loading modules, and route guards are correctly implemented and documented in `design.md`.
   - Verify that all new or modified Angular modules are properly imported and declared, and that module boundaries are respected according to the established architecture.
   - Ensure that any changes to Angular dependency injection, providers, and service scopes are correctly implemented and documented in `design.md`.
   - Verify that all new or modified Angular guards, resolvers, and interceptors are properly implemented, tested, and documented according to the established coding standards.
   - Ensure that any changes to Angular animations, styles, and theming are consistent with the project's design guidelines and do not introduce visual regressions.
   - Verify that all new or modified Angular unit tests are properly implemented, cover the relevant functionality, and pass successfully.
   - Ensure that any changes to Angular E2E tests are consistent with the implemented feature and accurately reflect the expected user interactions and outcomes.
   - Verify that all new or modified Playwright E2E tests are properly implemented, cover the relevant functionality, and pass successfully.
   - Ensure that any changes to the overall project structure, including folder organization and file naming conventions, are consistent with the established standards and documented in `design.md` if necessary.
   - Verify that all new or modified documentation, including `requirements.md` and `design.md`, accurately reflects the implemented changes and is kept up to date with the current state of the project.
   - Ensure that any changes to the project's README, contributing guidelines, or other high-level documentation are consistent with the implemented changes and provide clear guidance to developers and contributors.
   - Verify that all new or modified configuration files, environment settings, and project dependencies are properly documented, tested, and do not introduce regressions or security vulnerabilities.
   - Ensure that any changes to the project's build and deployment processes are consistent with the established standards and do not introduce errors or inefficiencies.
   - Verify that all new or modified scripts, automation tasks, and tooling are properly documented, tested, and do not introduce regressions or security vulnerabilities.
   - Ensure that any changes to the project's security policies, access controls, and sensitive data handling are consistent with the established standards and do not introduce vulnerabilities.
   - Verify that all new or modified security measures, including authentication, authorization, and encryption mechanisms, are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's logging, monitoring, and alerting mechanisms are consistent with the established standards and provide adequate visibility into system behavior and potential issues.
   - Verify that all new or modified logging, monitoring, and alerting configurations are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's performance optimization strategies, caching mechanisms, and resource management are consistent with the established standards and do not introduce regressions or inefficiencies.
   - Verify that all new or modified performance optimization measures, caching configurations, and resource management strategies are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's error handling, exception management, and fault tolerance mechanisms are consistent with the established standards and do not introduce unhandled errors or system instability.
   - Verify that all new or modified error handling, exception management, and fault tolerance mechanisms are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's backup, recovery, and disaster recovery strategies are consistent with the established standards and do not introduce risks to data integrity or system availability.
   - Verify that all new or modified backup, recovery, and disaster recovery measures are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's compliance with regulatory requirements, industry standards, and internal policies are consistent with the established standards and do not introduce non-compliance risks.
   - Verify that all new or modified compliance measures, audits, and reporting mechanisms are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's risk management strategies, threat assessments, and mitigation plans are consistent with the established standards and do not introduce new risks.
   - Verify that all new or modified risk management measures, threat assessments, and mitigation plans are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's incident response strategies, security incident handling, and post-incident analysis are consistent with the established standards and do not introduce gaps in the response process.
   - Verify that all new or modified incident response measures, security incident handling procedures, and post-incident analysis processes are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's communication strategies, stakeholder notifications, and coordination during incidents are consistent with the established standards and do not introduce gaps in communication.
   - Verify that all new or modified communication strategies, stakeholder notification procedures, and coordination mechanisms during incidents are properly implemented, tested, and documented according to the established standards.
   - Ensure that any changes to the project's post-incident review and lessons learned processes are consistent with the established standards and do not introduce gaps in continuous improvement.
   - Verify that all new or modified post-incident review and lessons learned processes are properly implemented, tested, and documented according to the established standards.
