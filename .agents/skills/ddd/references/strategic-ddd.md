# Strategic DDD — practical worksheet

## Context canvas

For each candidate Bounded Context, capture:

| Field | Questions |
|---|---|
| Name | What business language names this model? |
| Purpose | Which business capability does it serve? |
| Subdomain | Core, supporting, or generic? Why? |
| Owner | Which team/service owns decisions and data? |
| Ubiquitous Language | Which terms have precise meanings here? |
| Commands | What business intentions change state? |
| Queries | What information must users/other services read? |
| Invariants | Which rules must always hold? |
| Lifecycle | Which states and transitions exist? |
| Data ownership | Which records are authoritative here? |
| Integrations | Which APIs/events cross the boundary? |
| Consistency | Which operations need immediate consistency? |
| Failure behavior | What happens when dependencies are unavailable? |

## Context mapping questions

- Which context owns the authoritative meaning of this data?
- Is the integration synchronous or asynchronous, and why?
- Does the downstream context conform to an upstream model, or need translation?
- Is a published language or versioned contract required?
- What happens during schema evolution?
- Can the contexts be deployed and changed independently?

## Boundary heuristics

Useful signals for a boundary:
- different business language or rules;
- different lifecycle and invariants;
- separate ownership and release cadence;
- independent scaling or availability needs;
- different data authority;
- costly coordination when one model changes.

Weak signals on their own:
- different database tables;
- different CRUD screens;
- different technical layers;
- a desire to use a particular technology;
- one entity having many properties.
