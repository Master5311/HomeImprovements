# Step 13 – Local Deployment and Operations

## Goal
Run the application permanently on a home computer or server so family members can use it
from their phones and laptops on the home network.

## Tasks

### 13.1 Hosting options (pick one at deployment time)
| Option | Pros | Cons |
|--------|------|------|
| **A. IIS on Windows** (recommended if the PC runs 24/7) | Auto start, app pool recycling, Windows auth to SQL | Needs the IIS + ASP.NET Core Hosting Bundle; **WebSockets must be enabled** |
| B. Kestrel as a Windows Service (`UseWindowsService()`) | Simple, no IIS | Certificate and port management are manual |
| C. Docker container + SQL Server on the host | Portable | More setup on Windows Home |

### 13.2 Publish
- `dotnet publish src/HomeImprovements.Web -c Release -o C:\apps\home-improvements`
- Set `ASPNETCORE_ENVIRONMENT=Production`.
- Provide `ConnectionStrings__DefaultConnection` and `Seed__AdminPassword` as environment variables, or in an `appsettings.Production.json` that isn't committed to git.

### 13.3 Database
- Apply migrations with an **idempotent script**: `dotnet ef migrations script --idempotent -o deploy/migrate.sql`, then run it in SSMS. Alternatively, use a migration bundle (`dotnet ef migrations bundle`).
- SQL login and permissions: the app pool identity (or service account) gets the `db_datareader` and `db_datawriter` roles only. Migrations run under an admin account.

### 13.4 Network access and HTTPS (decided: own domain + Let's Encrypt)
The app is served **only over HTTPS**, with a certificate every device trusts automatically.
It stays reachable **only inside the home network**. Nothing is exposed to the internet.

**Prerequisites**
- A domain you own, e.g. `example.cz`. **Still open: which domain and DNS provider.**
- A DNS provider with an API for automatic DNS-01 validation, e.g. Cloudflare, Wedos, Active24, Azure DNS or Route 53. Check that win-acme or the chosen ACME client supports it.
- A fixed LAN IP for the host computer (a DHCP reservation in the router).

**Name resolution**
- Pick a subdomain, e.g. `home.example.cz`.
- Point it at the host's **LAN IP**, using one of these (to be chosen during deployment):
  - a. a public DNS `A` record with the private IP (e.g. `192.168.1.10`). This is simplest and works on all devices. Some routers block private IPs in public DNS answers (DNS rebinding protection), so add an exception there if needed. Or:
  - b. a local DNS override in the router or Pi-hole for `home.example.cz` → `192.168.1.10`.
- No port forwarding on the router is needed.

**Certificate**
- Use **DNS-01** validation, so Let's Encrypt never has to reach the server.
- Tool on Windows: **win-acme** (`wacs.exe`) with the DNS plugin for your provider.
  - IIS (option A): win-acme installs the certificate into the IIS binding for `home.example.cz:443`.
  - Kestrel (option B): win-acme exports a PFX to e.g. `C:\apps\certs\home.pfx`, and Kestrel loads it from configuration:
    ```json
    "Kestrel": { "Endpoints": { "Https": { "Url": "https://0.0.0.0:443",
      "Certificate": { "Path": "C:\\apps\\certs\\home.pfx", "Password": "<from env var>" } } } }
    ```
    Kestrel doesn't reload a changed certificate file by itself, so a post-renewal script restarts the service.
- **Renewal:** win-acme creates a scheduled task that renews every 60 days. Check after the first renewal that the new certificate is in use.
- The DNS API token is stored in win-acme's encrypted configuration, never in the repository.

**Firewall and ports**
- Add a Windows Firewall inbound rule for TCP 443 (Private profile only).
- Optionally listen on port 80 and redirect to HTTPS (`UseHttpsRedirection`). HSTS stays on.

**Family devices**
- Open `https://home.example.cz` in the browser. No certificate installation is needed.
- Add it to the home screen (Step 11).

### 13.5 Backups
- A scheduled SQL Server backup (Task Scheduler + `sqlcmd` running `BACKUP DATABASE HomeImprovements TO DISK=...`) every day, keeping the last 14 days.
- Note: SQL Server Express has no SQL Agent, so use Task Scheduler.

### 13.6 Updates
1. Back up the database.
2. Run the idempotent migration script.
3. Stop the site or service, copy the new publish output, and start it again.
4. Run a smoke test: sign in, open the overview, and record an activity.

### 13.7 Documentation to keep up to date
- `README.md`: how to run locally for development (prerequisites, user secrets, `dotnet ef database update`, `dotnet run`).
- `documentation/`: update the step files whenever the implementation differs from the plan.

## Acceptance criteria
- [ ] The app is reachable at `https://home.<your-domain>` from a phone on the home Wi-Fi, with a valid certificate (no browser warning).
- [ ] The app isn't reachable from outside the home network.
- [ ] The automatic certificate renewal task exists and a renewal dry run succeeds.
- [ ] It survives a reboot of the host (auto start).
- [ ] A daily database backup exists, and restoring it has been tested once.
