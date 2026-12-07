# MCIT

Complete existing MCIT source and the **1.0.1 offline deployment candidate** for Creatio 10.1.796.0, SQL Server and compatible .NET Framework.

This release is **not destination-installed or production-accepted**. Reviewer mappings and mandatory security corrections remain unapplied. Protected dispatch/grant flags remain false. No additional SRS functionality is included.

## Source and packages

- [UsrMCIT](UsrMCIT): 321 schemas (84 entities, 43 processes, 127 client units, 31 backend source schemas, 34 add-ons and 2 DCMs), resources/localizations, both additional C# files, reviewed portable data bindings and five SQL scripts.
- [UsrMCITUsrMCITPortal](UsrMCITUsrMCITPortal): application wrapper, preserved package UID.
- [Deployment release](deployment/1.0.1): original immutable installation/source/handover archives, checksums, instructions, evidence and unapplied security proposals.

The source combines the current read-only live implementation capture with reviewed deployment-specific bindings, SQL and application/package descriptors. Three existing explicit native namespace qualifications are retained from the deployment candidate only after confirming their live source has not otherwise changed. The current post-Compile-All 164-reference project file is used for future source builds. Two repository-only LESS assets are retained. Generated wrappers and scratch backups are excluded; native Creatio compilation regenerates those wrappers.

## Deployment status

Read [release status and source reconciliation](deployment/1.0.1/README.md) before installation. Existing archived candidate packages are preserved evidence, not an assertion that pending security substitutions were applied. Their 85-reference project differs from the current canonical source project; any refreshed build requires a new explicit archive/checksum and destination validation.

Install order: **UsrMCIT, then UsrMCITUsrMCITPortal**, after compatible licensed platform dependencies. Use supported Creatio/clio installation, never manually copy database tables or development DLLs. No unspecified destination, Realese reinstall, flag activation or IIS restart is authorized by these files.

## Acceptance and approvals

Start with the [consolidated final preparation report](deployment/1.0.1/final-preparation/FINAL-DEPLOYMENT-PREPARATION.txt), [installation/rollback runbook](deployment/1.0.1/final-preparation/INSTALL-AND-ROLLBACK.txt), [secure access plan](deployment/1.0.1/final-preparation/SECURE-NETWORK.txt), and [smoke tests](deployment/1.0.1/final-preparation/SMOKE-TESTS.txt).

Required remaining inputs: approved reviewer/security/scope mapping, a named licensed destination and compatible dependencies, installation/activation window and verified backups, private HTTPS/DNS/VPN/authentication design, genuine customer configuration and authorized test users/operators, and actual destination/second-device acceptance. No infrastructure evidence is fabricated.
