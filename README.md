# Decoupling Nullability with the Option Pattern in C#

This repository contains a complete, runnable C# 12 Console Application demonstrating the functional `Option<T>` pattern to eliminate defensive null checking in domain models.

It serves as the companion repository for the article: **"Stop Bloating Your Domain Entities with Null Checks"**.

---

## Overview

In traditional C#, reference types are implicitly nullable, which means standard codebases are littered with defensive `if (obj == null)` checks. This boilerplate pollutes the domain model and violates the Single Responsibility Principle by forcing business services to handle structural data absence logic.

The functional `Option<T>` pattern shifts the responsibility of handling absence away from the caller by wrapping optional data inside a type-safe container.

---

## Custom Option Implementation

A custom `Option<T>` struct is built from scratch without external libraries (like `LanguageExt`), demonstrating two core operations, plus a second `Reduce` overload used specifically to expose a common performance trap:

1. **`Map<TOut>(Func<T, TOut> mapping)`** — Translates or projects the inner value if it exists, skipping execution entirely if the `Option` is empty.
2. **`Reduce(Func<T> orElse)`** — Safely extracts the value, or invokes a fallback delegate. Because `orElse` is a `Func<T>`, the fallback logic only runs if the `Option` is genuinely empty — this is **lazy evaluation**.
3. **`Reduce(T defaultValue)`** — A second overload that takes an already-evaluated value instead of a delegate. This one is included deliberately to demonstrate the trap: since C# evaluates method arguments before the call, passing something like `Reduce(GetExpensiveDatabaseCall())` runs `GetExpensiveDatabaseCall()` immediately, every time, regardless of whether the `Option` actually needs a fallback.

The demo program calls both overloads side by side and times them, so the cost of eager evaluation versus lazy evaluation is visible directly in the console output rather than just asserted.

---

## Project Structure

* **`OptionPattern.slnx`** — Modern Visual Studio XML solution.
* **`src/OptionPattern.Demo/Program.cs`** — The self-contained demo program including the custom `Option<T>` type, domain models, services, and the eager-vs-lazy comparison.

---

## How to Run

Ensure you have the .NET 8 SDK or newer installed. From the repository root directory, run:

```bash
dotnet run --project src/OptionPattern.Demo
```

### Sample Output

```
=================================================================
DEMO: EAGER VS LAZY REDUCE EVALUATION IN OPTION PATTERN
=================================================================

--- SCENARIO 1: Alice has a 20% discount (Gold Membership) ---
We expect to calculate price without executing the database fallback.

[Running Eager Option (Reduce(T defaultValue))]:
  [FALLBACK-LOG] Fetching default discount from database...
Result: Alice price = $80.00 | Time taken: 509ms
(Notice: The database fallback was logged and executed anyway, causing latency!)

[Running Lazy Option (Reduce(Func<T> orElse))]:
Result: Alice price = $80.00 | Time taken: 0ms
(Notice: Bypassed database call entirely. Running in near 0ms!)

-----------------------------------------------------------------
--- SCENARIO 2: Bob has no discount (Standard Customer) ---
Both options should evaluate the database fallback as Bob is empty.

[Running Eager Option]:
  [FALLBACK-LOG] Fetching default discount from database...
Result: Bob price = $95.00 | Time taken: 512ms

[Running Lazy Option]:
  [FALLBACK-LOG] Fetching default discount from database...
Result: Bob price = $95.00 | Time taken: 507ms

=================================================================
```

**Reading the output:** Alice already has a discount, so `Reduce`'s fallback shouldn't need to run at all. The eager overload runs it anyway — and pays a ~500ms cost for it — while the lazy overload skips it entirely, finishing in ~0ms. For Bob, who has no discount, both overloads correctly invoke the fallback, since it's genuinely needed either way.
