# Security
Only the current release is maintained. The public project contains no hosted credentials, private notes or personal database.
- Report vulnerabilities using GitHub's private vulnerability reporting / Security tab when available. Do not put secrets or real note contents in public issues.
- Do not expose the development backend directly; production needs HTTPS, a strong unique secret, authenticated accounts, appropriate filesystem and DB permissions and verified backups.
- User data is scoped to the authenticated account; no ordinary account can read or modify another account’s notes. The public-user admin view hides note bodies and titles. When syncing, the operator with database access can still access server-stored data. The project does not implement end-to-end encryption. Use a dedicated password manager for credentials.
- Separate local profiles prevent accidental cross-account sync. They do not replace OS user isolation or disk encryption on a shared computer.
- Updates require user confirmation; SHA-256 integrity is checked against the trusted HTTPS manifest, not a third-party code-signing certificate. Protect admin accounts and release infrastructure. Retain previous version for rollback.
- Public cloud accounts are isolated. Registration does not grant access to any other person’s notes or private database; the public service has fair-use quotas. Self-hosting is available.
