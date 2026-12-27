# DeskNotes self-hosted backend

This is the portable Flask/SQLAlchemy backend for DeskNotes. Configure your own server and accounts; the public source does not grant access to another person's cloud, and no hosted credential, note content, device identity, database, or production release package is included.

## Local development (Windows / Linux / macOS)

Python 3.10+ recommended (validated on Python 3.11). From the repository root containing `server/`:

```shell
python -m venv .venv
# Linux/macOS: source .venv/bin/activate
# Windows PowerShell: .venv\Scripts\Activate.ps1
python -m pip install -r server/requirements.txt
python -m server.create_admin --username admin
python -m server.create_user --username demo-user
python -m server.app
```

The development server listens on loopback at http://127.0.0.1:8777/; admin at http://127.0.0.1:8777/admin/. A local SQLite database defaults to the ignored `server/data/` directory. The development session secret is generated randomly per process; set a unique persistent secret if you want sessions to survive restart. Do not expose the Flask development server to the Internet.

Admin and sync accounts are separate. The operator commands ask for a password interactively and do not print or store plaintext passwords. Existing account password reset requires an explicit option. Self-service signup is **disabled by default**, including development. To enable it deliberately on your own test server, set `DESKNOTES_ALLOW_REGISTRATION=true` before startup (Windows PowerShell: `$env:DESKNOTES_ALLOW_REGISTRATION="true"`). Prefer operator-provisioned accounts for private deployments. The environment flag only affects signup, not ordinary login. A new self-registered account is marked public and subject to configured quotas; existing and operator-provisioned accounts are exempt.

Run tests (isolated in-memory databases, synthetic accounts and packages):

```shell
python -m unittest discover -s server/tests -v
```

## Production self-hosting

1. Create a dedicated service account and a dedicated MySQL/MariaDB database/user with only the privileges needed for this database. Apply the generic `server/schema.sql` as the DB operator (review the database name first). Use MySQL/MariaDB with utf8mb4. For a small private deployment, an explicit SQLite file is also possible with suitable concurrency and backup limits; do not use a public/exposed filesystem.
2. Put the repository at your chosen service directory, install dependencies in a venv, and create a separate writable data and releases directory accessible only to the service account.
3. Copy `deploy/desknotes.env.example` to a protected environment file outside the repo, set mode 600, replace the database URL, domain and secret. Generate a new secret with `python -c "import secrets; print(secrets.token_urlsafe(48))"`. Set `DESKNOTES_ENV=production`. Production explicitly requires a database URI, strong unique secret, and HTTPS public base URL. Never commit the resulting file. Keep registration false unless you deliberately want public signup.
4. With the same environment loaded, run `python -m server.create_admin --username admin` and `python -m server.create_user --username your-user` locally as the authorized operator. Repeat for approved accounts. Never distribute the admin credentials.
5. Adapt `deploy/desknotes-api.service.example` to your own paths/service account. Run Gunicorn on loopback only. Adapt the Nginx location example inside a real TLS vhost with a valid certificate and route prefix; configure matching `DESKNOTES_PUBLIC_BASE_URL` and the Windows client's server endpoint. Do not expose Gunicorn directly or use HTTP for real notes/updates.
6. Check `GET /api/health` under the selected prefix; unauthed note sync, device check, and admin API requests must be rejected. Keep firewall rules, DB privileges and TLS current. Use a verified backup/restore procedure and restrict access to the database and backup files. Notes are server-stored data under account authentication, not end-to-end encrypted; do not treat the service as a secrets vault.

## Public cloud signup limits and privacy

The application can be offered with a public hosted service or self-hosted independently. Self-hosted installations start with signup disabled; explicitly set `DESKNOTES_ALLOW_REGISTRATION=true` if you intend to accept public signups. The default free-tier safeguards are configurable in the protected service environment:

| Setting | Default |
| --- | --- |
| `DESKNOTES_PUBLIC_MAX_ACCOUNTS` | 200 self-registered accounts |
| `DESKNOTES_PUBLIC_MAX_STORAGE_BYTES` | 20 MiB per public account (UTF-8 note text, RTF and selected metadata) |
| `DESKNOTES_PUBLIC_MAX_ACTIVE_NOTES` | 1000 active notes |
| `DESKNOTES_PUBLIC_MAX_TOTAL_NOTES` | 3000 note records including deletion tombstones |
| `DESKNOTES_PUBLIC_MAX_DEVICES` | 20 registered devices per public account |
| `DESKNOTES_PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR` | 3 registration attempts/hour per source IPv4 address or IPv6 /64 |
| `DESKNOTES_PUBLIC_SIGNUP_GLOBAL_PER_HOUR` | 30 registration attempts/hour globally |

The signup gate is database-serialized between workers. Account and note quota checks use a user-row lock on MySQL/MariaDB or a serialized write transaction on SQLite. Existing note deletion and reductions are possible even when a quota is exceeded; new records/tombstones cannot grow past a hard quota. Over-limit growth is rejected with HTTP 413, signup or device limits with HTTP 429 and a retry message. Nothing is automatically sold or upgraded. Operators should monitor storage and adjust capacity consciously, not remove these safeguards blindly.

Only trust a loopback proxy's overridden `X-Real-IP` header after verifying the proxy configuration. If applicable set `DESKNOTES_TRUST_LOCAL_PROXY=true` (the supplied Nginx example overwrites the header); otherwise leave false. Rate limiting keeps a keyed pseudonym rather than raw addresses in the signup-rate table; old entries are pruned during later successful signup attempts. Proxy/web server logs may retain request metadata according to your own retention policy.

### Privacy model

Every note belongs to the authenticated ordinary account. Pull, upsert, deletion and device registration are scoped server-side by the token's user; client-supplied account identifiers are not trusted. Identical note or device IDs can safely coexist under different accounts. HTTPS protects transport.

The server database stores note text and RTF, so this is **not end-to-end encryption**. The server operator with direct database or backup access can technically access stored information. The admin web API does not expose public self-registered users' titles, bodies, RTF, category/source or previews; it displays only record metadata/lengths/counts and status. Ordinary authorized account previews retain existing sensitive-content masking. Device metadata includes account association, device identifier/name, installed version, latest heartbeat and push receipt. Never store passwords, recovery codes, financial credentials or regulated confidential material merely because a note is categorized as private. Choose self-hosting if you need independent control of storage and backups.

The public `GET /api/public/info` endpoint returns the current registration flag and configured limits, without account or note contents.

## Existing databases

Before upgrading, make and verify a backup and stop writers during the migration. The migration only adds missing schema objects and preserves existing note bodies, tombstones, timestamps and accounts. MySQL DDL may commit implicitly, so retain your backup. Do not assume an old server's timestamps need shifting; the generic migration does not rewrite timestamps.

```shell
python -m server.migrate_schema
python -m server.migrate_schema --apply --backup-confirmed
```

The first command is a read-only schema plan. Start/reload the server only after migration and health checks.

## Releases and push reminders

The admin version page accepts ZIP packages containing `DeskNotes.exe`; each upload computes a SHA-256 manifest by version. The server validates safe file names, HTTPS update origin, ZIP structure and actual hash before offering the one-click push. Clients authenticate device check-ins and receive a matching-version push ID; they report receipt and their installed version. Upgrading requires the user to click the reminder, and the client independently verifies the package hash. A previously registered device is shown offline after three minutes without a check-in; older clients must first upgrade to a push-aware version before they appear.

Only an authenticated administrator with the session CSRF token can trigger the web push action. A server operator already authorized to manage the service can alternatively use `python -m server.push_release_operator --version X.Y.Z --sha256 HEX` (dry-run), then append `--confirm-push` to publish a reminder. Do not share the production credentials or push state. No cloud vendor or paid service is required.

Main routes (relative to the configured prefix):

- `GET /api/health` service status.
- `GET /api/public/info` public signup and quota configuration (no account/notes).
- `POST /api/auth/login` authenticated sync account setup; `POST /api/auth/register` only if explicitly enabled.
- `GET/POST /api/sync/notes` per-account sync and tombstones, with optional category/source metadata.
- `GET /api/version/latest` public release manifest (no private device data).
- `POST /api/update/check` authenticated device registration and heartbeat.
- `GET /admin/` protected administration UI; release status and push actions under its authenticated API.

Historical snapshots are archival source only, not deployment recommendations. They have known older functionality and should not be substituted for the current backend.
