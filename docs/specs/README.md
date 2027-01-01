# Specifications

These documents say how WebDriverBiDi.NET must behave. They are written for the people who maintain and review it, and are
not part of the published documentation.

| Document | Says | Status |
|---|---|---|
| [Supported use and guarantees](supported-use.md) | What users can rely on, and what the library relies on them to do | Draft |
| [Transport](transport.md) | How sessions and commands begin, run and end | Draft |
| [Connection](connection.md) | How messages are exchanged with the remote end, and what a custom connection must do | Draft |
| [Events](events.md) | How events reach handlers, collectors and subscribers, and what becomes of their failures | Draft |

## Which one decides

Supported use outranks the specifications, and the specifications outrank the code. If the code breaks a rule, the code is
wrong, unless the rule is changed first and on purpose. A specification describes behavior, not classes, locks or other means,
so the code can be restructured without changing it.

Data (the size and depth of messages, and the shape of users' types), threads, and .NET Framework have no specification of their
own. The code is checked directly against what supported use says about them.

## Rules

Each rule has a number, such as `T-12`, that is never reused once these documents have been committed. It says which guarantee (`G1` to `G8`, numbered as in
[Guarantees](supported-use.md#guarantees)) it supports, and how it is checked:

- **Test:** at least one test fails if the rule is broken, and names the rule.
- **Review:** tests can show a breach but can't prove there is none, so a reviewer also checks the code against the rule.

Meeting the specification means that every rule holds. For each rule, a review reports one of three results: it holds, it is
broken, or this was not established.
