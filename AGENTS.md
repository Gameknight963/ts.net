# Working on ts.net

## Project direction

- Compile actual TypeScript using Microsoft’s compiler frontend.
- Write the compiler in C#, using System.Reflection.Metadata for assembly output.
- Use `--no-dynamic` when developing typed compiler and runtime paths. Keep
  the existing dynamic implementation available for compatibility.
- Expand TypeScript support while improving performance.
- Aim to beat V8 substantially, but support performance claims with measurements.
- When an approach stalls, inspect the generated IL and machine code, compare
  equivalent C#, and investigate what V8 does.
- Keep trying promising approaches. If repeated attempts indicate that the
  approach needs reconsideration, explain the evidence.

## Implementation

- Preserve TypeScript behavior when optimizing. Use proofs or runtime guards
  with a correct fallback.
- Prefer safe C# code. Use unsafe code only where it makes sense.
  Put these observations under artifacts; do not commit them.
- Do not introduce dependencies with licensing obligations without discussing
  those obligations first.

## Design review before implementation

For each substantial compiler change, review the approach before implementing
it. Runtime measurements judge the result; they do not establish that the
design is sound.

1. Write the desired generated code first: a small TypeScript example,
   equivalent efficient C#, and the TypeScript behavior that must be preserved.
   Use this as a concrete implementation target.
2. Trace why the compiler does not produce that code. Where output exists,
   inspect the IL and optimized machine code. Identify the responsible
   decision: storage, calls, boxing, control flow, or another specific cause.
3. Have an independent reviewer challenge the proposed fix before
   implementation. Does it address a general case? Where does it fail? Does it
   duplicate an existing optimization? Is there a simpler approach? Resolve
   these questions before investing in the implementation.
4. Implement one complete path, including ordinary cases and cases requiring
   a fallback. Then use differential tests and the code generation acceptance
   checks to judge the result.

Keep design notes and experiments under artifacts. Prefer one consistent
implementation of a general decision over rediscovering it in individual
loop optimizations. For example, decide when a function can use a typed
delegate and when it requires the general callable representation, then
apply that decision consistently.

## Validation and benchmarks

- Test supported behavior against Node.
- Compare equivalent workloads and verify matching results.
- Compare performance-sensitive generated code with equivalent and idiomatic C#.
- Decompile and rebuild generated assemblies through C# when investigating IL
  quality; inspect both IL and optimized machine code.
- Use focused screening experiments first. Repeat measurements for promising
  changes; avoid rerunning broad benchmarks without a specific reason.
- Use Release builds, warmup, repeated measurements, and fresh processes.
- Distinguish execution time from startup and compilation time.
- Inspect generated code or allocation measurements when explaining an
  optimization. Do not assume the JIT removes something merely because it could.
- Keep experiments and raw benchmark results under artifacts.
- State the limits of the evidence. One microbenchmark does not establish
  overall application performance.

Good:
“This loop improved from 5.3 ms to 1.6 ms and no longer allocates.
Node measured 0.68 ms on the same workload.”

Bad:
“The runtime is now three times faster.”

The good example identifies the workload and comparison. The bad example
generalizes a specific result to the whole runtime.

## Code generation acceptance checks

- Runtime performance is the primary optimization objective. Measure compiler
  speed separately; it does not substitute for faster generated programs.
- Start performance work with
  `dotnet run --project tests/codegen-quality -c Release -- check --inspect`.
  It checks objects, closures and promises against Node and C# references,
  saves IL and native code, and ranks the failing cases. These are starting
  cases, not a claim of complete workload coverage.
- Pick one failing case and write its measured bottleneck and intended change
  in the progress update before editing the compiler. Keep working on that
  case until the change is validated, ruled out by evidence, or reprioritized
  by the maintainer. Do not replace implementation with unrelated experiments.
- Save the before report. For an optimization, run
  `dotnet run --project tests/codegen-quality -c Release -- check --case NAME --compare BEFORE/report.json --require-improvement --inspect`.
  Include other affected cases for shared compiler/runtime changes. A passing
  change requires a clear runtime improvement and no measured material
  regression; allocation reductions alone do not establish a runtime win.
  The overall performance targets may still fail. Report both outcomes.
- A correctness error, failed check or inconclusive measurement is not a
  completed performance improvement. Do not loosen targets, change references
  or simplify workloads to obtain a passing result. Fix measurement problems
  explicitly and take a fresh baseline when the protocol changes.
- Add differential tests for the affected behavior, including cases that must
  retain the general path. Do not special-case fixture names or hard-code
  benchmark iteration counts. General proofs may use constants and bounds.
- Inspect the hot method and relevant helpers. When IL quality is in doubt,
  retain the existing requirement to decompile/rebuild and compare equivalent
  C#. A faster idiomatic C# implementation alone does not prove the IL writer
  is responsible or justify changing backends.
- Keep performance changes reviewable: compiler/runtime implementation,
  relevant tests, before/after results and the remaining gap. Artifact-only
  prototypes do not count as production compiler improvements.
- When changing these checks, run
  `dotnet run --project tests/codegen-quality -c Release -- self-test`.
  It deliberately injects wrong results, slower output,
  extra allocations, misleading controls and regressions.

## README and documentation

Occasionally update the README’s Current Performance section when new
measurements make it more useful, especially after meaningful improvements
or the addition of representative workloads. Routine fluctuations and
temporary slowdowns do not each need an update.

You may restructure the performance tables, add columns, or add more tables.
Include enough context to understand what the measurements compare.

Leave the rest of the README to the maintainer unless something is factually
incorrect. Do not create additional documentation unless requested.

| Avoid | Prefer |
|---|---|
| These groundbreaking results demonstrate the tremendous potential of our architecture. | Arithmetic seems quite fast, which gives me hope that other workloads can improve too. Objects and any operations still need substantial optimization. |
| Scalar replacement improves deabstraction across the managed execution pipeline. | Temporary objects no longer allocate in this benchmark. That’s encouraging, though V8 is still faster here. |

Avoid hype and unexplained jargon. Say what the results suggest and why they
are encouraging or disappointing.

## Commit messages

Make focused commits with plain, readable titles. Assume the reader knows
the repository’s purpose but has not followed the conversation.

Name the concrete change. Short titles are usually sufficient, but longer
titles are fine when they improve clarity. Length itself is not the problem.

| Avoid | Prefer |
|---|---|
| Add replaceable Native AOT assembly writer and shared runtime | C# assembly writer |
| Use portable Crust standard-library imports | Use angle bracket imports |
| Export checked TypeScript IR with owned native snapshots | Pass TypeScript compiler results to Crust |
| Lower TypeScript to IL in Crust and emit assemblies directly | Compile directly to IL |
| Extend statement lowering with switch dispatch and parameter initialization | Support switch statements and default parameters |
| Verify default-argument evaluation and nested-loop control flow | Create tests for default arguments and nested loops |
| Make calls to Microsoft’s compiler safe | Remove unsafe code in calls to Microsoft’s compiler |

The preferred titles tell the reader what changed without making them decode
internal terminology. Removing unsafe code is also a more precise claim than
making code safe.

“Fix bugs” and “Update tests” are understandable, but too vague to be good
defaults. Name the bug or the behavior being tested.

Use “Initial commit” for an initial project import when that describes the
commit adequately.

### Commit bodies

Extended descriptions are rarely necessary. When a body is useful, explain
the reason for a decision or a consequence that the title does not convey.

For the title “C# assembly writer”:

| Avoid | Prefer |
|---|---|
| Uses Native AOT. | Uses Native AOT so the Crust compiler can link with it as a native library. |

The preferred body explains why Native AOT is used. The other merely names
the technology.

Omit the body when the title already explains the change sufficiently.
