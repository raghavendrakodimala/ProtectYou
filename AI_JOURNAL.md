# AI Working Journal — ProtectYou Claims Workbench

A running log of how AI was directed, challenged and overridden during this assessment.
Roles: the human is the candidate. "Orchestrator" is the main Claude Code session; it delegates to specialist agents (`insurance-domain-expert`, `business-analyst`, `solution-architect`, and so on) defined in `.claude/agents/`.
Split of authorship (decision H19, revised twice): the AI drafts the factual log (*AI-drafted*: intent, output, files, decisions). The candidate is not an insurance domain expert, so for each reason and reflection the AI also drafts a plain-language explanation of the "why" (**AI draft of the why**). The candidate rewrites it in their own words under **Your words**. Entries with both are marked *AI-assisted, human-edited*. Delete each AI draft once your own words replace it, or keep it and say what you changed.

Time spent: about a week in total (the candidate's estimate), with dedicated, consistent time needed to make progress. Per-entry times are not recorded; each entry points here.

---

## 001 — Domain-first start
- **Date:** 2026-12-14 · **Your time:** see total above · *AI-assisted, human-edited*
- **Intent:** Before any requirements, have an insurance claims SME agent read the whole client brief and draft the domain and business rules. The brief is "deliberately underspecified", so the domain model is the first decision, not an afterthought.
- **AI output:** `insurance-domain-expert` produced `specs/00-domain-rules.md`: a brief extract with page references, a glossary, 52 domain rules (DOM-01…52) covering lifecycle, reserves and payments, currency, cover, documents, repairer messages, caseload flags, audit, personal data and concurrency, plus 15 known gaps, 12 questions and 18 domain risks.
- **Human direction:** chose a domain-first order: SME rules → interview → requirements.
- **AI draft of the why:** The brief leaves the business rules open on purpose, so the panel is testing whether the candidate can turn a vague ask into rules a real adjuster would recognise. Writing requirements first would have meant guessing those rules inside each user story. Getting an insurance specialist to write them first gives one agreed source that every later document must follow, and makes the domain choices easy to defend in the role-play.
- **Your words:** The brief asked for a web application and left the choice of technology to me. I noticed it was in the insurance domain. For any business that needs technology to drive it, the key thing is domain knowledge. First you understand the domain, its key terms and glossary, and the general business rules of that domain. I am not a domain expert, so I took help from AI and created a domain SME agent, which helped me understand the business rules. The whole application revolves around domain-specific rules, so Domain-Driven Design is the architecture that fits here. That is why I started with the insurance domain rules before the code: the requirements must follow the business rules.

## 002 — Challenging the SME draft (AI caught AI)
- **Date:** 2026-12-14 · **Your time:** see total above · *AI-assisted, human-edited*
- **Intent:** Review the SME draft critically before asking the human anything.
- **Orchestrator review (§7, OR-1…OR-9):**
  - most of the 52 rules were tagged MVP, too much for a 4-hour build;
  - an HTTP status code was written into a domain rule;
  - "closed is read-only" blocked late repairer invoices;
  - a 0-decimal currency was recommended for showmanship, not because the brief needs it;
  - time zone handling was mixed into date-of-loss rules.
- **Human direction:** asked the SME to re-review its own document, then to re-verify it against the original brief PDF page by page.
- **What the SME found wrong in its own draft (C1–C24):**
  - "Reserve" had two meanings: still-to-pay in the glossary, total estimate in the rules. That would compute outstanding wrongly.
  - Close rules contradicted each other, and a Settled close with unspent reserve could never complete.
  - `Approved` was a dead end: no route back for new information, no decline.
  - A retried payment would be reported as "stale" even though it had succeeded, because the version check ran before the idempotency check.
  - Missing basics: file notes and the insured vehicle or property.
- **Brief verification (§0):** all quotes and page numbers correct, but seven SME opinions were tagged as brief facts. The brief's questions on service boundaries, sync vs async, slow responses and data freshness, and the README's "how to run" and "design decisions" items, were missing or thin. This added DOM-55…60.
- **Outcome:** 50 exact edits applied (E1–E50); the review text was later folded into `specs/00-domain-rules.md` (see its revision table).
- **AI draft of the why:** An AI expert can sound confident and still be wrong. Its first draft gave "reserve" two meanings, which would have produced wrong money figures. Asking it to re-check its own work, and then to re-check against the original brief, caught errors before any code existed, when they cost nothing to fix. It also separated what the client actually said from the expert's opinions, which matters when the panel asks "where does the brief say that?".
- **Your words:** A term in a domain can have more than one meaning, depending on the context. To understand what a term means to different departments in the same domain, we need to record its definition in each context. In the first pass the AI agent records the definitions. A second pass is needed to check what was recorded and correct the mistakes. I asked for the re-check against the brief so that anything missed could be found and put right.

## 003 — Domain and project decisions (interview)
- **Date:** 2026-12-14 · **Your time:** see total above · *AI-assisted, human-edited*
- **Format:** five structured interview rounds, highest build impact first; all answers recorded in `specs/00-domain-rules.md` §10 (H1–H20).
- **Decisions:**
  - budget: 4 h build, with spec time not counted;
  - scope: the §8 cut plus DOM-55…60;
  - financials: a single reserve as movements, plus recorded payments;
  - claims: seeded only;
  - markets: six, 2-decimal currencies, labelled as assumed;
  - identity: adjuster picker header, not security;
  - ownership: all see, the assignee acts;
  - lifecycle: the SME 5-state model with a closure outcome;
  - repairers: in-app simulated thread;
  - cover: flag plus an override reason to approve;
  - thresholds: config defaults, labelled;
  - excess: shown, payments net;
  - documents: disk plus DB metadata;
  - stack: PostgreSQL and Angular Material;
  - process: auth-test rule waived by ADR with actor-header tests instead, a branch per phase, the AI drafts the journal, escalate only scope or domain changes.
- **Where the human went with the AI:** every domain question followed the SME recommendation as revised by the re-review.
- **Where the human chose differently from the AI's suggestion:** the journal. The AI recommended that it log facts only and the human write the reasoning; the human chose to have the AI draft everything.
- **AI draft of the why:** Each answer followed the expert because the candidate is not an insurance specialist and the expert's recommendations had already been challenged and corrected (entry 002). The candidate's own judgement went into the project choices: how much time to spend, what to leave out, and how to run the work. Asking the highest-impact questions first meant the decisions that shape the most code were settled before anything else.
- **Your words:** I followed the expert's recommendations because they were valid and should be taken into account. The decisions on budget, scope, stack and how far to expand the brief were my own.

## 004 — Architecture direction: domain-driven design
- **Date:** 2026-12-14 · **Your time:** see total above · *AI-assisted, human-edited*
- **Human direction:** adopt domain-driven design. Business rules drive the technology; when market rules change, the architecture should absorb the change without breaking existing functionality. The `solution-architect` must take this up when the architecture foundations are laid (Phase 2). Recorded as H21.
- **AI note for the architect discussion:** DDD here means an isolated domain model (claim aggregate, value objects such as Money and DateOfLoss, domain errors, policies and thresholds as configuration). It does not mean heavy infrastructure. The architect should weigh tactical patterns against the 4 h budget and record the result in an ADR.
- **AI draft of the why:** Insurance rules change by country and over time, for example new thresholds, new regulators or new currencies. If those rules are scattered through screens and database code, each change risks breaking something. Keeping the rules in one central part of the code, in the business's own language, means a market change touches one place and is easy to test. The caution is not to over-build: the architect should use only the parts of domain-driven design that pay off in a small app.
- **Your words:** We are working in the insurance domain, so the application should depend on the business rules, not on the technology or on any particular architectural pattern.

## 005 — SME review of the human's answers
- **Date:** 2026-12-14 · **Your time:** see total above · *AI-assisted, human-edited*
- **Intent:** The human is not a domain expert, so the `insurance-domain-expert` reviewed all answers H1–H21 against the 60 domain rules before requirements.
- **AI output:** an answers review (applied in `specs/00-domain-rules.md`). The verdict was ready for Phase 1 with conditions. Seven conflicts were found in combining the SME's own earlier recommendations:
  - the "assignee only" rule blocked Pick up and Reopen;
  - a mistaken payment could never be corrected;
  - fixed seed dates would make the flags drift;
  - the "spoof-resistant" claim was untrue for a header picker;
  - policy status today was used instead of cover at the date of loss;
  - reserve retries could be double-counted;
  - "$" was ambiguous across AUD, SGD and USD.
- **SME recommended changing a human decision:** H19 (AI drafts the whole journal) carries rubric risk; recommended a split.
- **Human decisions:**
  - H22: an "All open claims" summary for the business stakeholder;
  - H19 changed to AI facts / human reasons;
  - H23: confirmation plus file-note workaround for mistaken payments, with Void as stretch item 1;
  - all consistency fixes accepted (E51–E83, plus field defaults in §3.13).
- **AI draft of the why:** Being honest about not being a domain expert, the candidate asked the expert to check the candidate's own answers rather than assume they were right. The fixes were accepted because each one closed a real gap, for example an absent adjuster's claims being frozen, or a wrong payment that could never be corrected. On the journal, the candidate accepted the advice that the reasons must be in their own words, because the panel will ask them to explain each decision.
- **Your words:** I feel good when an expert corrects my answers. Sometimes I am only partly right, and sometimes I am wrong. Experts recognise this, and by correcting my answers they help me grow. I agree that the reasons in this journal should be in my own words. They tell the hiring panel a lot about how I think, reason and make judgements as I carry the development of the task forward.

## 006 — Plain-language briefing and a scope change
- **Date:** 2026-12-15 · **Your time:** see total above · *AI-assisted, human-edited*
- **Intent:** The candidate asked for the client ask and the expert's decisions in plain language, then changed the scope after reading it.
- **Human direction (scope change):**
  - a login page with dummy credentials instead of the adjuster picker;
  - a simulated money-transfer page that records the payment, with no real payment system;
  - simulated emails, in whatever form fits the business;
  - costs split into types;
  - automatic excess deduction;
  - management dashboards, with mockups from the UX designer for review;
  - India as a market;
  - AI help with writing the journal "why" (H19 revised again).
- **AI output:** the `insurance-domain-expert` turned each change into rules (DOM-62…105) and edits (E84…E131), applied in `specs/00-domain-rules.md` Revision 3. It estimated the changes at 5.5–8 h on top of the 4 h build and proposed three tiers.
- **SME recommendations:**
  - per-adjuster logins plus a read-only Manager, not a single shared `demo/demo` account, so attribution and the "only the assignee acts" rule still work;
  - payments count as paid only when confirmed, and can be cancelled before they are sent;
  - automatic notifications for approval, decline and payment, kept separate from the repairer thread;
  - excess taken from the first indemnity payment(s), once per claim;
  - India as a seventh market, or in place of Singapore if the list must stay at six.
- **Human decisions (H24–H31):**
  - Tiers A + B are committed scope: login and Manager role, notifications, India, payment lifecycle, automatic excess.
  - Cost types are designed in from the start.
  - Stretch, in order: Manager dashboard, Manager approval of large payments, manual claimant email, India surveyor flag. Void payment moves to README "next".
  - Six markets, with India replacing Singapore.
  - The build will exceed the brief's 5 h hard cap; the README declares the real time and why.
- **Where the human went against the AI:**
  - cost types now (the SME suggested deferring them unless Tier C);
  - exceeding the time cap (the orchestrator flagged the conflict with the brief).
- **AI draft of the why:** The original "known gaps" list left out things a real claims operation can't run without: knowing who is acting, money actually moving, customers being told about decisions, and the excess being applied. Simulating them shows the panel these flows are understood, not skipped. Cost types were brought forward because the expert said they are cheap to build in now and expensive to add later. Going past the time cap is a deliberate trade-off: a more complete and realistic workbench in exchange for declaring the overrun openly, rather than hiding it or cutting core flows. India replaces Singapore so the count still matches the brief's "six markets" while adding a market with distinctive rules (Indian number formatting, IRDAI).
- **Your words:** I wanted to extend the application from a basic MVP so that it simulates a real application. The login screen, payments, emails, excess and dashboards should show a deep study and understanding of the domain and the business. I added cost types from the start because I wanted them in the application, and if the expert suggests corrections later, they are easy to change without introducing regressions. At first I expected to complete the MVP within the 5-hour window, but I decided to take it forward as a full implementation.

## 007 — One domain document
- **Date:** 2026-12-15 · **Your time:** see total above · *AI-assisted, human-edited*
- **Human direction:** keep a single Markdown file for the domain rules. The three SME review files were removed from `specs/`; every fix they proposed was already applied to `specs/00-domain-rules.md`, which now opens with a revision table pointing to the commits that hold the full review texts.
- **AI draft of the why:** One binding document means every agent and reviewer reads the same rules, with no risk of building from an old review's superseded wording. The evidence of how the AI was challenged is not lost: the revision table summarises each review, and git keeps the full texts.
- **Your words:** Domain rules are the key to any business. They should be kept in one place, and every other layer of the application revolves around them.

## 008 — Business-only rules, system design notes, and a workflow check
- **Date:** 2026-12-15 · **Your time:** see total above · *AI-assisted, human-edited*
- **Human direction:**
  - rewrite the domain rules so they are easy to understand;
  - keep only insurance business rules in them and move all software detail (login mechanics, storage, error codes, architecture, process decisions) into `specs/00-system-design-notes.md`;
  - have the domain expert walk the whole business workflow and report anything pending or missing.
- **Process note:** the first two rewrite attempts were interrupted when the sessions ended; a third run from the committed version completed. An automated word check confirmed that no technical terms remain in the domain rules.
- **AI output:**
  - the SME confirmed the rewrite was faithful, with six small wording slips;
  - the walkthrough found 17 gaps (W1–W18), including four dead ends: an absent adjuster freezing a claim and its payments, a Duplicate closed in error that could never be reopened, no way to find a closed claim, and claims that could go silent with no flag;
  - it also found a real money error: on reopen the reserve was said to drop to zero, which would make outstanding negative after payments.
- **Human decisions (H32–H38), all as the SME recommended:**
  - take over a colleague's claim with a reason;
  - reopen a wrongly closed Duplicate;
  - Closed claims list and claim-number search;
  - three new flags (no reserve, no follow-up date, payment needs action);
  - excess shown in the approval letter and the repairer advice;
  - decline reason plus a customer-facing explanation;
  - new decline reason InformationNotProvided.
- **AI draft of the why:** Business people must be able to read and challenge the rules without wading through software terms, and developers need the technical detail in one place they can design from. Splitting the two keeps each readable. The workflow check matters because rules written topic by topic can each look right while the journey between them breaks. Walking a claim end to end, including awkward cases like an absent colleague or a failed payment, is how those breaks show up before any code exists.
- **Your words:** Having the expert walk through the whole claim workflow gives us complete feedback, instead of limiting it to individual business rules.

## 009 — Regulatory research, role boundaries, and the Phase 1 SRS
- **Date:** 2026-12-15 · **Your time:** see total above · *AI-drafted log*
- **Research:** the SME researched the unconfirmed assumptions, and a separate agent read primary sources directly. Corrections found:
  - India surveyor threshold INR 50,000 on loss before excess (was 20,000 on net reserve);
  - India settlement clock runs from the final survey report;
  - the "7 days" figure has two meanings;
  - the "no rejection for missing documents" rule is confirmed only for health insurance.
  Decisions H39–H42; confidence labels toned down.
- **Process changes by the human:**
  - engineers must conform to the design including UML;
  - design roles split: solution architect writes the high-level design and signs off business fit, lead engineer writes the low-level design, a new software architect reviews it in a loop until approved, full-stack engineer implements only;
  - each agent definition lists what it owns, never does, and hands off.
- **Phase 1:** the business analyst wrote `specs/features/claims-workbench/requirements.md` as an SRS. The SME found three real errors, including a reserve that could be cut below waiting payments (a gap in the domain rules themselves) and a letter failure that would have undone a closure. Fixes applied; 93 stories merged to 69 with no scope cut.
- **Human decisions:**
  - H43 Manager starts on All open claims;
  - H44 payment approval (stretch 2), researched against real insurers' authority limits;
  - H45 performance targets: the human challenged the analyst's 2-second target as too slow; the solution architect agreed and set 200–300 ms for server responses, with realistic exceptions for first load and uploads.
- **Your words:** I wanted the application to be built with feedback from every kind of expertise, so I needed agents who are specialists in their own fields. The general expectation of any application is a response in milliseconds, and most industries set the response time at 200 to 300 ms in their non-functional requirements.

## 010 — Phase 2 design, review loop and approval
- **Date:** 2026-12-15 to 2026-12-16 · **Your time:** see total above · *AI-assisted, human-edited*
- **AI output:**
  - `solution-architect` wrote the high-level design (context, component and deployment UML, layering, technology choices, performance and security targets) with ADR-0001 to ADR-0014;
  - `lead-engineer` wrote the low-level design (domain classes, state machines, sequence diagrams, data model, API contracts, Angular state tree);
  - `software-architect` reviewed the low-level design over three rounds plus a final check and approved revision 6;
  - `solution-architect` signed off business fit, and `devops-security-engineer` approved the security review;
  - `ux-ui-designer` wrote `ui-spec.md` with Excalidraw wireframes and colour mockups;
  - `project-manager` wrote `tasks.md` (110 MVP tasks and 12 stretch tasks); `lead-engineer` audited it, asked for changes, and passed it on re-audit.
- **Human decisions:** H46–H51 (dashboard period, reopen reasons with total, period by reported date, up to 3 documents per repairer message, re-approval of a reopened claim, warning when excess is due but not deducted). The repository was moved out of OneDrive before implementation. Phase 2 approved on 2026-12-16.
- **AI draft of the why:** Separating the people who write the design from the person who reviews it means mistakes are caught by someone who did not make them. Each review round found real problems that would otherwise have reached the code. Breaking the work into small tasks, each with a command that proves it works, means progress can be checked step by step and nothing is built that the design does not name.
- **Your words:** Yes, it was worth it. No application can survive on its initial design; it changes over time.

## 011 — Phase 3 start, display text in resource files (H52) and a parallel team (H53)
- **Date:** 2026-12-16 · **Your time:** see total above · *AI-assisted, human-edited*
- **AI output (implementation):** T0.01–T0.05 built one at a time by `full-stack-engineer`, each checked with its proof command and `/verify-sdd-slice`. Small issues found along the way (a placeholder start-up file, the test runner on SDK 11, start-up settings details) were ruled on by `lead-engineer` and approved by `software-architect` before commit. T0.06 stopped itself when H52 landed, because its message was written in code.
- **Human direction:**
  - H52: no hard-coded user-displayed text. API errors, screen text, start-up messages, letters and the labels of configured business codes all live in resource files; English now, ready for more languages. The human chose to move the configured labels too, accepting a rebuild to change them, and had requirements FR-125, NFR-15 and VN-01 reworded (revision 2.2).
  - H53: build with 10 engineers in parallel, 5 on the screens and 5 on the backend, managed by the lead engineer and the orchestrator.
- **AI output (design):** the solution architect wrote HLD-6.15 and ADR-0015; the lead engineer wrote LLD revision 7/7.1; the software architect asked for changes once (10 findings) and approved round 2; the domain expert corrected the letter texts, decline-reason labels, complaints lines and 16 of 48 error titles; security approved; the project manager restructured `tasks.md` into two tracks and waves, and the lead engineer's audit found 19 dependency gaps that the old one-at-a-time rule had hidden. The build estimate rose to about 11–14.5 h (H52 adds about 3–5 h).
- **AI draft of the why:** Keeping words out of code means wording can be reviewed and changed in one place, and a second language later becomes a translation job instead of a code change. Routing a mid-build change back through design and review is slower in the moment, but it is what stopped the parallel plan from letting tasks start before the things they depend on existed.
- **Your words:** Messages and text shown to users should not be hard-coded as strings in the code. They may change over time, and such small changes should not disturb the code. I used parallel engineers to make faster progress and speed up development.

## 012 — Runtime concerns (H54), the Phase 3 gate (H55) and a credentials shortcut withdrawn (H56)
- **Date:** 2026-12-16 · **Your time:** see total above · *AI-assisted, human-edited*
- **Human direction (H54):** use modern C# and .NET 11 features (records, record structs, runtime-async) where they fit, and have engineers handle concurrency, logging, global exception handling and rate limiting.
- **AI output:**
  - The solution architect wrote HLD-6.16 and ADR-0016: built-in rate limiter and request timeouts, one global exception handler, source-generated structured logging, cancellation rules, generally available language features only, and no new package.
  - The lead engineer placed each type kind (LLD-H54).
  - The AI flagged that runtime-async is still a preview feature.
- **Where the human chose:** runtime-async stays off; rate limiting is built, with permissive limits (this reverses an earlier "declare it as a gap" decision, RK-7). The H54 changes and four screen decisions were approved at the H55 gate. The estimate rose to about 13–18 h.
- **H56, a shortcut withdrawn:** the human first wanted to type the database login into `appsettings.json`. The AI added a placeholder, then moved the credentials into dotnet user-secrets once they were entered. The approved security design keeps passwords out of the repository, and a later `.claude` hook (entry 016) now blocks a password written into these files.
- **AI draft of the why:** Rate limiting, timeouts and a single error handler are what keep a service usable when something goes wrong, so they belong in the design even for a demo. Preview features were left off because a demo that breaks on an SDK update is worse than one that uses older syntax. The credentials episode shows the value of a written design: the quick route was tempting, but the design already said where secrets go, so the fix was a move, not a debate.
- **Your words:** I wanted to use the latest features and get their benefits in the application. I wanted runtime-async because it avoids the state machine, but I left it off because it is still a preview feature.

## 013 — Running a parallel AI team, and where the human corrected it
- **Date:** 2026-12-16 to 2026-12-17 · **Your time:** see total above · *AI-assisted, human-edited*
- **What happened:**
  - Up to 10 engineer agents worked at once, each in its own git worktree, and merged one at a time. Each merge was checked against its task's proof command.
  - QA agents wrote the Playwright end-to-end specs in parallel.
- **Human direction:**
  - To finish sooner, the human moved engineers to a cheaper, faster model and lightened per-task audits. Design-gap reviews by the lead engineer and software architect were kept unchanged.
  - The human later raised the team to 10 engineers plus 5 QA engineers.
  - The human approved screen decisions H57 (a History link focuses the exact row; six screen details dropped) and H58 (upload shows a busy button, no progress bar).
- **Where the human caught the AI:**
  - The solution architect's repository layout mixed code, documents and specs at the top level. The human called it out, and the layout was cleaned up (and moved again in entry 014).
  - The project-manager agent stalled mid-task. The human noticed, and the orchestrator restarted it.
- **AI draft of the why:** Parallel agents cut elapsed time, but only because each one had an isolated worktree, a single task and a proof command. Without those, ten agents editing one tree would have broken each other's work. Keeping the design-gap reviews while lightening everything else traded speed for safety only where it was cheap. The layout complaint is a reminder that an agent can follow its brief and still produce something a person finds hard to navigate.
- **Your words:** Expensive models take a long time to reason through. The engineers had to work to the instructions of the lead engineer and the coordinator, so I felt an expensive model was unnecessary. The design reviews were already finalised, so no change to the design was needed at that point. The folder structure was poorly organised, and I wanted to improve it for easier navigation. That taught me that supervising agents are better at allocating tasks and getting the work done within the given time frame.

## 014 — Stretch features, clean code, a new layout and the squash
- **Date:** 2026-12-17 to 2026-12-18 · **Your time:** see total above · *AI-assisted, human-edited*
- **What was built:** S1 manager dashboard, S2 approval of large payments, S3 simulated claimant email, S4 India surveyor advisory, and the 5,000-claim stress dataset.
- **Mistakes the AI made and caught before merge:**
  - A record's members were in the wrong order, which would have broken the agreed field order of the payment summary.
  - Seed tests still expected 29 claims after the stretch seed added two.
  - An Edge-only keyboard race in the payment dialog was fixed by deriving a value instead of setting it.
  - The stress test needed a much longer hang timeout, because seeding takes about 3 minutes.
- **Human direction:**
  - A clean-code pass, audited by the lead engineer (24 findings) and applied by two engineers without behaviour changes.
  - Move the code under `src/` and the tests under `tests/` (the human chose a root `tests/` folder and kept Angular's inner `src`).
  - Squash Phase 3 into one commit, push the phase branches, and merge into `main` without pull requests.
- **Cost of the squash, owned:** the per-task commit history of Phase 3 is gone; the backup tags were deleted at the human's request. The per-task record (each task, its proof command and result) is kept in `specs/features/claims-workbench/tasks.md`.
- **AI draft of the why:** The squash kept `main` readable as a story of phases, but it removed the step-by-step evidence the assessment brief asks for. The trade-off was accepted because the task list keeps that evidence in a more readable form, and every change after the squash is a normal commit.
- **Your words:** Clean-code principles help reviewers understand the code, instead of asking why it was written this way. The ask was a meaningful commit history, so I chose one commit per phase. I skipped pull requests because there is no human reviewer to do meaningful reviews and give feedback.

## 015 — CI catches what local runs missed
- **Date:** 2026-12-18 · **Your time:** see total above · *AI-drafted log*
- **First CI run:** 1 of 1,797 integration tests failed. A migration test stepped the database back, and its outcome depended on which tests had run before it: rows left by the payment-approval tests broke an older constraint. Locally the tests ran in groups, so the order never exposed it. Fixed by resetting the test database first.
- **The AI tried a shortcut and was stopped:** to keep the history at one commit, the orchestrator tried to amend the commit and force-push. The permission classifier blocked the force-push, so the fix went in as a normal commit. Force pushes are now blocked by a project hook as well (entry 016).
- **A random failure:** later a sign-in test failed once. It checked that the response did not echo the value "42", and the random trace ID in the response happened to contain "42". The test now ignores the trace ID.
- **AI draft of the why:** Tests that pass locally can still hide order and timing assumptions; an independent CI run is a second reviewer that does not share the author's habits. The blocked force-push is a small example of why safety rules belong in tooling rather than in the agent's good intentions.
- **Your words:** When CI caught failures, I took it that there were real failures in the code. Without local runs, there is no point in running CI builds.

## 016 — Auditing the AI set-up itself, and independent reviews that found a real bug
- **Date:** 2026-12-18 · **Your time:** see total above · *AI-assisted, human-edited*
- **Human direction:** compare the Claude Code set-up against a Claude architecture study guide (CCAR-F) and fix the gaps.
- **Gaps found and fixed:**
  1. No independent audit or QA had covered the work merged after the S1 dashboard.
  2. The instructions still said "one task at a time", contradicting the parallel team.
  3. The audit skill was a list of about 50 vague "ensure…" lines. It was rewritten with explicit report and skip criteria, severity rules and an output format.
  4. Every agent had every tool. Tools are now scoped per role, with "do not use for" boundaries.
  5. Hard rules were only written in prompts. A `PreToolUse` hook (`.claude/hooks/guard.mjs`) now blocks force pushes, new NuGet or npm packages, and passwords in config files. It blocked the orchestrator's own test command the moment it went live.
  6. A duplicate orchestrator agent was marked reference-only.
- **What the independent reviews found:**
  - The lead engineer's fresh audit found a **blocker the implementing engineer had missed**: approving or rejecting a payment left the payment number out of the idempotency fingerprint. A reused key on a second payment would have replayed the first decision. It was fixed, with tests that fail without the fix.
  - QA found six acceptance criteria with no automated test, and one test whose title named the wrong criterion. All were closed; one more (approvals do not expire) was added later. Every S1–S4 criterion now has a test.
- **AI draft of the why:** The engineer who wrote the approval endpoints also wrote their tests, and both shared the same blind spot. A reviewer with no stake in the code found it in one read. The same logic applies to the set-up: rules the AI "should" follow fail some of the time, while a hook fails never.
- **Your words:** I studied the guide first and then focused on the AI set-up, which is useful for developing the application. It showed me that independent reviews are necessary to catch bugs. Human and AI engineers both make mistakes, and those should be put right as early as possible.

## 017 — Measuring performance, including a miss
- **Date:** 2026-12-18 · **Your time:** see total above · *AI-drafted log*
- **AI output:** QA measured first load with Lighthouse and API cold start:
  - Largest Contentful Paint was 0.81–0.94 s against budgets of 1.5 s (warm) and 2.5 s (cold).
  - Cold start was **6.0 s against a 5 s target**: about 3.4 s goes on the first database connection and model building, and 1.1 s on the first request.
  - QA also found that static files are sent with `no-store`, so a returning browser downloads the bundle again.
- **Human decision:** record the figures honestly in the README and list both fixes under "What next". They were not built, because both are design changes.
- **AI draft of the why:** A miss that is measured and explained is worth more to a reader than a target quietly dropped. The cold-start requirement was "report only", so recording it is meeting the requirement, and the README names the likely fix.
- **Your words:** I want to fix it, but not now, because we need to submit this project as soon as possible.

## 018 — Preparing the submission against the brief
- **Date:** 2026-12-18 · **Your time:** see total above · *AI-drafted log*
- **Human direction:** check the brief's guiding questions, deliverables, submission instructions and walkthrough format against the repository.
- **Findings:**
  - The guiding questions were answered, but spread across a long design document.
  - This journal stopped at the start of Phase 3.
  - The Phase 3 squash weakens "meaningful commit history".
  - The walkthrough script was a 45-minute demo (decision T11), not the brief's four parts (presentation 15–20 min, Q&A 10, stakeholder scenario 10, your questions 5).
- **AI output:**
  - The README gained a "guiding questions" section, the main alternative for each ADR, and a note on the commit history.
  - The walkthrough was rewritten into the brief's four parts, with a "why not X?" crib sheet.
  - Journal entries 012–019 were drafted.
- **Your words:** Both are important: checking the repository and checking the brief's deliverables. But what matters most is what you take into account after studying the brief.

## 019 — Reflection: AI's effect on pace and quality
- **Date:** 2026-12-18 · **Your time:** see total above · *Facts AI-drafted; the reflection must be the candidate's own*
- **Facts for the reflection:**
  - **Elapsed time:** 2026-12-13 to 2026-12-18.
  - **Estimated effort:** about 13–18 h, well over the brief's 5 h cap, declared in the README (H31).
  - **Scope:** 168 tasks checked off in `tasks.md` at the end. The Phase 2 plan had 110 MVP and 12 stretch tasks; H52–H54 and the parallel restructure added the rest.
  - **Tests at the end:** 1,513 domain tests, about 1,830 integration tests in CI, 969 front-end unit tests and 322 Playwright tests on Chromium and Edge.
- **Where the AI was wrong and caught:**
  - **By the AI itself:** the SME's double meaning of "reserve" (002).
  - **By the expert reviewing the human's answers:** seven conflicting rules (005).
  - **By an independent audit:** the payment idempotency blocker (016).
  - **By QA:** untested acceptance criteria (016).
  - **By CI:** an order-dependent test and a random test failure (015).
  - **By tooling:** a force push blocked, and the hook stopping the AI's own command (015, 016).
  - **By the human:**
    - the 2-second performance target (009);
    - the repository layout (013);
    - the stalled agent (013).
- **Your words — reflection on AI's impact on delivery pace and quality:**
  - It would definitely have taken longer without AI, because a human is usually slower than AI.
  - Phase 3 took longer and got harder because, when building a real product, every stakeholder needs to be involved, and that changes the initial plans and designs.
  - I trusted AI neither too much nor too little: I reviewed its decisions and suggestions and gave feedback at every phase.
  - Next time I would definitely set up a detailed plan rather than going straight to execution.
