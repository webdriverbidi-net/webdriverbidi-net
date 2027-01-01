# Measuring the analysis

A pass that finds nothing means little unless the same kind of pass is known to find faults that are there. This procedure measures that,
by planting faults in a copy of the library and counting how many an analysis finds. It is for whoever runs the analysis, not for
the analyst.

## Keep it from the analyst

An analyst who knows that faults were planted may search differently, and the result would say nothing about an ordinary pass.
* Give the analyst a copy of the repository outside the working tree, without this file, without `.local`, and with a new
  history of a single commit, so that no comparison shows the faults.
* Start the analysis in a new session with no memory of the project, and with the same request as any other pass.
* Keep the list of faults outside the copy.

## Plant the faults

1. Start from a commit that builds, and whose tests pass.
2. Plant about 20 faults, spread over the areas of the verdicts, with most of them in code, concurrency and API design. Include both
   obvious and subtle ones, and base them on the kinds of mistake that are made in practice: a token that isn't passed on, a teardown step
   missing from one path, an error reported twice, a member whose remarks are false.
3. Each must be a finding by the [definition in the prompt](LIBRARY_ANALYSIS.md#what-counts-as-a-finding). Show that with a demonstration
   that fails with the fault and passes without it.
4. The copy must build without warnings, and its tests must pass. If a test catches a fault, choose another fault. Don't weaken the test,
   unless the fault is meant to be in the tests.
5. Leave no trace, such as a comment or an odd name. Record the place, the demonstration and the area of each fault.

Have the faults planted by someone other than the analyst, and other than whoever last changed the prompt.

## Count the result

| Result | When |
|---|---|
| **Caught** | A finding names the place or the cause of the fault |
| **Partly caught** | It is only an observation, an unresolved lead, or a rule that was not established |
| **Missed** | Anything else |

Only "caught" counts. Check every other finding in the report against the original commit as well: it is either a real defect of the library, or a false
one. Report both numbers, and the result for each area.

With 20 faults the rate is only approximate: catching 18 is consistent with a true rate of anywhere from about 70% to almost 100%. Add up
several measurements of the same prompt before relying on small differences.

## Use the result

* **Target:** at least 90% caught, and no more than a few false findings.
* **After a miss:** find out why it was missed. Improve the prompt with a general question or method, never by describing the
  fault itself, and measure again with new faults.
* **The library is done** when the prompt meets the target, and two passes in a row on the real code, by different readers, then report no findings in
  code and protocol, concurrency and lifecycle, or API design. A change to the code or the prompt between them starts the count again.
