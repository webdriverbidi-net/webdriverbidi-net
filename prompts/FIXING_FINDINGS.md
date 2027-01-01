# Editing project code

If you are asked to make changes to this library, keep the following concepts
in mind:
* The unit tests for the primary `WebDriverBiDi` library, the
`WebDriverBiDi.Firefox` and `WebDriverBiDi.Chromium` vendor-specific libraries,
the `WebDriverBiDi.Extensions` library, the `WebDriverBiDi.Logging` structured-logging integration, and the
`WebDriverBiDi.Analyzers` project (together with its
`WebDriverBiDi.Analyzers.CodeFixProviders`) currently provide 100% code coverage
for lines, branches, and methods, under **both** the Debug and Release build
configurations. If you are asked to make changes to any of these projects, you
must maintain that 100% coverage for lines, branches, and methods in both
configurations.
* The convention for code in this project is to avoid the use of the `var`
keyword in the C# language. You should adhere to this convention for any code
you generate. **IMPORTANT**: While this convention applies to code within the
project itself, it does _not_ apply to code in the documentation in the `docs`
directory.
* The tests in this project are written using the Microsoft Test Platform (MTP)
test runner. This means that the legacy VSTest runner command line arguments
used with `dotnet test` do not apply. When running tests for a specific project,
you will need to supply the project with the `--project` command line argument.
Code coverage is generated using the `--coverlet` command line argument, **not**
`--collect:"XPlat Code Coverage"`.

## Fixing a finding

* **Fix the class.** List the places the broken rule applies again before starting, since the code may have changed,
and fix every one that breaks it in the same change. If one is left, say which and why.
* **Guard the class.** Where the rule can be checked by a program, add a test that lists the places itself and fails
for a new one that breaks the rule, as those in `test/WebDriverBiDi.Tests/Conventions` do. Include a check that the
list is not empty. Where it cannot, write one table-driven test with a row for each place. These tests are the
project's lasting record of what was found, so do not commit analysis reports. They belong in the existing test
projects, and need no new CI job.
* **Prove the test.** Confirm that each new test fails without the fix, for the reason it names.
* **Check the change.** Ask the questions of the [checklist](LIBRARY_ANALYSIS.md#the-surfaces) of every member the change touches, and of its
callers. A fix is new code, and in this library's lifecycle code a fix has often left or caused a neighboring defect.
* **Report what turns up.** A defect found while fixing is a new finding: search for its class before moving on.

## Reviewing the fixes together

Fixes that are each correct can still break one another, or break something that none of them was about. When the last
fix is made, and before the branch is merged, review all of them as one change:
1. Give the review to a fresh reader where you can: a separate agent that is given the two commits, before the first
fix and after the last, and the [checklist](LIBRARY_ANALYSIS.md#the-surfaces), but not the findings, the report or the reasons for the
changes. Otherwise, do it yourself from the combined diff, without the report open.
2. Build both commits in copies outside the working tree. For every member the combined diff touches, and its callers,
ask the questions of the checklist, and run the same probes against both builds. Include overlapping operations, hooks
and callbacks that throw, and measurements of time and memory. Compare how long the test suites take as well.
3. List every difference in behavior between the two builds. Only then compare the list with the commit messages. Each
difference must be one that a commit intended. Any other is a regression, even if all the tests pass.
4. Fix every regression before the merge, by the rules for [fixing a finding](#fixing-a-finding), then review those
fixes in the same way. A defect that both builds have is a new finding, not a regression: report it to the user.

Report the differences found, how many were intended, and what was done about the rest.
