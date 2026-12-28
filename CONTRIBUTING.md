# Contributing to Unio

Issues and pull requests are welcome. You only need to accept the [Contributor License Agreement (CLA) 1.0](CLA.md) when you submit a pull request.

## What the CLA covers

You keep your rights in your work. You give Benjamin Abt permission to use, sell and relicense your contribution, including under the MIT License, MITNC-1.0 or commercial terms. The patent license goes to Benjamin Abt, who may grant sublicenses.

Unio is currently distributed under [MIT + NO CLAUDE (MITNC-1.0)](LICENSE). It permits personal and commercial use subject to its conditions, including the notice requirements and exclusions. Accepting the CLA does not give you a separate MIT license to Unio.

## Submitting a pull request

1. Read the [CLA](CLA.md). Make sure you can grant the rights for all changes, including work by co-authors or owned by your employer or client. List any third-party material and its license in the summary.
2. Check the box at the top of the pull request description yourself. If the box is missing, copy the first line of the [template](.github/pull_request_template.md) and change `[ ]` to `[x]`. Leave a blank line before your summary.

The required **Verify CLA checkbox** job checks the description again after edits and new commits. GitHub reports the result automatically. The job has read-only access to pull requests and runs without checking out contributor code. If someone else edits your description, review the changes and save the description yourself to reconfirm. The maintainer and automated pull requests from Dependabot and Copilot are exempt from the checkbox.

## Build and test

See [Build and test](readme.md#build-and-test) and the [quality guide](docs/quality.md). CI requires 100% line and branch coverage.
