# Security

**English** · [Deutsch](SECURITY.de.md)

Veeam-REST-Monitoring is a private hobby project without support and without warranty (see the note at the top of the
[README](README.md)). Questions about installation or usage are not answered.

## Reporting a vulnerability

Hints about **real security vulnerabilities** are very welcome – thank you in advance! The program stores the credentials of
a Veeam account, so problems with the password storage, the certificate check or the HTML output matter most.

- Please report them **privately** via the repository's *Security* tab → **Report a vulnerability**, not as a public
  issue, so the problem can be fixed before it becomes known.
- Describe what is affected, how it can be exploited and – if possible – how to reproduce it.
- Remove passwords, server names and other confidential data from logs and screenshots.
- There is no guaranteed response time; fixes go into the latest version only.

## Hardening checklist for operators

- Use a separate Veeam account that only has the *Backup Viewer* role ([step 1](docs/1-set-up-veeam.md)).
- Allow access to the REST API port only from the monitoring machine.
- Compare the certificate fingerprint during setup, and do not use `--insecure` permanently: it switches the certificate check off.
- Prefer a profile over a password in the command line or in PRTG parameters. Administrators of the machine can
  decrypt the password stored in the profile ([details](docs/2-set-up-program.md#where-is-my-password)).
- Treat the HTML dashboard as confidential: it contains job, server and repository names. Publish it internally only,
  preferably with access protection.
- Download the program only from the [releases](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases) of this
  repository and compare the SHA-256 value. The released EXE is not signed; you can
  [sign it yourself](docs/2-set-up-program.md#if-the-virus-scanner-blocks-the-program).
