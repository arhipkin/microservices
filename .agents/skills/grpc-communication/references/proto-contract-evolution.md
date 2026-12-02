# Protobuf Contract Ownership and Evolution

## Ownership

- The service that provides a capability owns its `.proto` contract and its compatibility policy.
- Keep transport messages separate from Domain, EF Core, and internal Application models.
- Do not centralize unrelated service contracts in a shared DTO package or generic BuildingBlocks project.
- In a monorepo, a repository-local contract reference may be appropriate, but ownership must remain with the provider service.

## Compatibility checklist

- Never change an existing field number.
- Reserve deleted field numbers and names; never reuse them.
- Prefer additive fields and tolerant readers.
- Treat enum additions as potentially unknown to older consumers.
- Avoid changing field types, cardinality, `oneof` membership, or semantics incompatibly.
- Use expand/contract deployment when a breaking change cannot be avoided.
- Introduce a new API package version (for example `identity.v2`) only when a genuinely incompatible contract is required.
- Add automated Protobuf breaking-change checks when a suitable tool is selected and integrated into CI.

## Review questions

1. Does the RPC represent a capability owned by the provider?
2. Are messages expressed in stable business/API language rather than persistence language?
3. Are pagination, timestamps, optionality, and unknown enum values handled deliberately?
4. Can old and new clients coexist during rolling deployment?
5. Is the contract's distribution and generated-code strategy explicit?
