# Code signing policy

**ShellFlow v1.0.0 is unsigned.** The project is preparing to apply to the SignPath Foundation. No signing certificate has been granted. The Windows build workflow produces unsigned files and cannot publish releases or submit signing requests.

## Who is responsible

| Role | Account | Responsibility |
| --- | --- | --- |
| Author and committer | [@sudoKG](https://github.com/sudoKG) | Maintain the source, build scripts and repository. |
| Reviewer | [@sudoKG](https://github.com/sudoKG) | Review changes from other contributors before merging, including dependencies, build steps and workflow permissions. |
| Signing approver | [@sudoKG](https://github.com/sudoKG) | Review the exact commit, build, artifact and release version before manually approving each signing request. |

One maintainer currently holds all three roles. Everyone with project access must use multi-factor authentication on GitHub and on SignPath when provisioned. The maintainer must update this page when roles change.

## Scope and approval

1. Only the ShellFlow executable built from the [official repository](https://github.com/sudoKG/ShellFlow) is eligible. User scripts, example workflows, third-party binaries, forks and files supplied outside the build are excluded.
2. The maintainer reviews the source and build changes, including the [Windows workflow](https://github.com/sudoKG/ShellFlow/actions/workflows/build.yml). A signing candidate must come from a reviewed release tag on the history of `main`. All jobs leading to a signing request must run on GitHub-hosted runners.
3. The approver checks the tag, commit, successful test results, GitHub artifact ID, product name, filename and version against the release. Only the executable in the matching `ShellFlow-unsigned` artifact may be submitted. Pull requests and ordinary branch builds cannot request signing.
4. Every signing request requires manual approval in SignPath. Approval of a pull request or a successful build alone never authorizes signing.
5. Before publishing a signed release, verify the returned Authenticode signature, expected publisher, timestamp and version. Use the same signed executable for both downloads. Recompute SHA-256 checksums after signing. If verification fails, stop publication and investigate.
6. Release notes must link to this policy and state the signing status. For releases actually signed through the Foundation, include the following credit.

> Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)

## Checking a download

Compare the result of `Get-FileHash .\ShellFlow.exe -Algorithm SHA256` with the checksum for the same version on [GitHub Releases](https://github.com/sudoKG/ShellFlow/releases). For a ZIP, check the ZIP checksum before extracting it. To inspect the executable's publisher and signature in PowerShell, run

```powershell
Get-AuthenticodeSignature .\ShellFlow.exe |
    Format-List Status, StatusMessage, SignerCertificate, TimeStamperCertificate
```

For v1.0.0 the expected status is `NotSigned`. A matching checksum verifies that the bytes match the published file. A signature on ShellFlow covers the executable only. Review the PowerShell code in each workflow before running it.

## Reporting a problem

If a download has an unexpected checksum or signer, stop using it. Report the release URL, filename and observed hash through the [project's issue tracker](https://github.com/sudoKG/ShellFlow/issues). Omit personal data, private scripts and credentials. The maintainer will investigate, suspend affected releases as appropriate and cooperate with the signing provider on any suspected misuse.

See the [privacy policy](https://github.com/sudoKG/ShellFlow/blob/main/PRIVACY.md) for data handling, third-party services and removal instructions.
