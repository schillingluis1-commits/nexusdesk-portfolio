# Deploying NexusDesk

This guide puts NexusDesk on the internet with HTTPS, daily backups and basic monitoring. Everything lives in
[`deploy/`](../deploy). You can try the whole setup on your own computer first (section 1). Section 2 covers a
real server.

## What runs where

```
 Internet ──HTTPS──▶  web (Caddy)  ──▶  api (NexusDesk.Api)  ──▶  postgres
                     :80 / :443         restricted login           no open port
                     certificates,      nexusdesk_app                 ▲
                     Angular app                                       │
                                        migrate (runs once per start) ─┤  database owner
                                        backup (daily pg_dump) ────────┘  database owner
```

| Container | Job |
|---|---|
| `web` | Caddy. It gets and renews the HTTPS certificate, serves the Angular app, forwards `/api` and `/health` to the API, and adds the browser security headers (HSTS, Content Security Policy …). |
| `api` | The NexusDesk API. It logs in as `nexusdesk_app`, which cannot change tables and is limited to one tenant per request (row-level security). Its cookie-signing keys live on a volume, so updates don't sign everyone out. |
| `migrate` | Applies database migrations as the database owner, then stops. The API only starts after it succeeds. |
| `postgres` | PostgreSQL 18. It is not reachable from the internet, and its network has no internet access. |
| `backup` | Once a day it writes a complete database backup to `deploy/backups/` and deletes backups older than 14 days. |

## 1. Try it on your computer

Your computer needs ports 80 and 443 free (or set `HTTP_PORT`/`HTTPS_PORT` in `.env`).

```bash
cd deploy
cp .env.example .env
# Put two different passwords into .env (POSTGRES_PASSWORD, NEXUSDESK_APP_PASSWORD), e.g. from:
openssl rand -hex 24
docker compose up -d --build      # first build: a few minutes
docker compose ps                 # migrate: "Exited (0)", everything else: "Up"
```

Open **https://localhost**. The browser warns about the certificate. That is expected for `localhost`, because
Caddy signs it with its own local certificate authority. Accept the warning and register an organization.

The automatic check `./smoke-test.sh` registers a test organization and restarts the API. It also **restores a
backup over the database**. It refuses to run unless the domain is `localhost`. CI runs it on every pull
request, followed by the browser tests through the production stack.

**Shortcut:** `./deploy/demo-up.sh` does all of this: it creates `.env` with random passwords, starts the stack
and loads demo data, which `docker compose run --rm seed-demo` can also do by itself. You can then sign in as
`demo@nexusdesk.example` / `nexusdesk-demo-2026`. Never load demo data on a real server: everyone knows
that password.

To stop the stack: `docker compose down`. To delete its data too: `docker compose down -v`. This removes the
volumes of the *production* stack (`nexusdesk-prod`), never your development database.

> **Image build fails with "Unable to load the service index" / "bad address"?** Docker Desktop on this computer
> cannot resolve internet names inside builds. Set a DNS server in Docker Desktop → Settings → Docker Engine
> (`"dns": ["1.1.1.1", "9.9.9.9"]`) and restart Docker Desktop. A real Linux server doesn't have this problem.

## 2. On a real server

What you need:

- **A small Linux server in Germany or the EU** (GDPR), for example a cloud server with 2 CPUs, 4 GB RAM and
  Ubuntu 24.04. It costs a few euros a month. A data processing agreement (AVV, Art. 28 GDPR) with the provider
  is required, because NexusDesk stores your customers' personal data.
- **A domain**, e.g. `nexusdesk.example.de`. In your domain provider's DNS settings, add an `A` record pointing to
  the server's IPv4 address (and an `AAAA` record for its IPv6 address, if it has one).

Then, once:

```bash
# On the server, as a user with sudo rights:
curl -fsSL https://get.docker.com | sh          # installs Docker + Compose (official script)
sudo ufw allow OpenSSH && sudo ufw allow 80 && sudo ufw allow 443/tcp && sudo ufw allow 443/udp && sudo ufw enable
git clone https://github.com/schillingluis1-commits/nexusdesk-portfolio.git && cd nexusdesk-portfolio/deploy
cp .env.example .env && nano .env               # NEXUSDESK_DOMAIN=nexusdesk.example.de + two new passwords
sudo docker compose up -d --build
```

Caddy requests the certificate from Let's Encrypt within a minute. Then **https://your-domain** works. Never run
`smoke-test.sh` on the server.

Security basics for the server: log in with an SSH key (not a password), and turn on automatic security updates
(`sudo apt install unattended-upgrades`).

### Updating to a new version

```bash
cd nexusdesk-portfolio && git pull && cd deploy
sudo docker compose up -d --build     # builds new images, runs migrations, then restarts the API
```

Signed-in users stay signed in. Before a big update, make a backup first (below).

## 3. Backups

- **Automatic:** daily at `BACKUP_TIME` (default 02:30, `TZ` Europe/Berlin), kept `BACKUP_KEEP_DAYS` (14) days,
  in `deploy/backups/`. Each file is a complete database dump (`pg_dump` custom format) that only its owner
  (root on a server) can read. Note: a backup contains every customer and invoice.
- **Now:** `docker compose exec backup nexusdesk-backup now`
- **List:** `docker compose exec backup nexusdesk-backup list`

**Restore** (this replaces the whole database with the backup):

```bash
docker compose stop api
docker compose exec backup nexusdesk-backup restore /backups/nexusdesk-2026-12-09_023000.dump --yes
docker compose start api
```

The restore runs in a single transaction. If it fails, the database stays as it was.

**Important: copy backups off the server.** A backup on the same disk does not survive a lost server.
Copy `deploy/backups/` regularly to a second place in the EU, e.g. storage at another provider
(`rsync`/`rclone`), and test a restore now and then. This is not automated yet; it needs a storage provider
decision.

**Keeping invoices (GoBD):** German law requires keeping invoices for 8 years (§ 147 AO / § 14b UStG). 14 days of
backups protect against accidents. They are **not** an archive. Long-term archiving is a separate topic to
discuss with a tax advisor.

## 4. Monitoring

| What | How |
|---|---|
| Is NexusDesk up? | An external uptime monitor calls `https://your-domain/health/ready` every few minutes and alerts you when it doesn't return 200. This status covers the API and database together. Any uptime service works, ideally an EU one. |
| Are containers running? | `docker compose ps`. All of them restart by themselves after a crash or a server reboot (`restart: unless-stopped`). |
| Logs | `docker compose logs -f api` (JSON lines), `… web` (one JSON line per request), `… backup`. Each container keeps at most 50 MB of logs. |
| Did last night's backup run? | `docker compose logs backup` shows "Backup written" with the file size. |

## 5. Settings reference (`deploy/.env`)

| Setting | Meaning |
|---|---|
| `NEXUSDESK_DOMAIN` | The address users type. `localhost` = local test with a local certificate. |
| `POSTGRES_PASSWORD` | Password of the database owner (migrations, backups). |
| `NEXUSDESK_APP_PASSWORD` | Password of the API's restricted login. |
| `BACKUP_TIME`, `BACKUP_KEEP_DAYS`, `BACKUP_DIR`, `TZ` | Backup schedule, how long backups are kept, where they go, the time zone. |
| `HTTP_PORT`, `HTTPS_PORT` | Ports on the server (keep 80/443 for a real domain). |
| `PROXY_SUBNET` | (optional) Network of web server ↔ API, default `172.31.250.0/24`. Change it only if it collides with another network. |

Use letters and digits only in passwords (they go into connection strings). The two passwords take effect only
when the database is **first** created. Changing them later also needs `ALTER ROLE … PASSWORD` in the database.
