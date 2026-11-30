# URL Shortener

A .NET 10 / C# 14 URL-shortening system composed of independently deployable services and an Aspire AppHost.

![Short URL Creation](Assets/Creation.png)
![Short URL Details](Assets/Details.png)
![Short URLs List](Assets/List.png)

## Architecture

- **Web** — Blazor Web App using Interactive Auto rendering, ASP.NET Core Identity, email confirmation, and cookie authentication.
- **Gateway** — YARP reverse proxy for routing, destination resolution, rate limiting, authentication/authorization, and session affinity.
- **Management** — owner-scoped create, list, detail, and delete APIs. SQL Server stores URLs, idempotency records, separate created/deleted outboxes, and the visited-event inbox.
- **Redirection** — resolves short codes, redirects with HTTP 302, uses Redis as a cache, and stores URL mappings, separate created/deleted inboxes, and a visited-event outbox in its own SQL database.
- **Kafka** — carries created, deleted, and visited integration events. Outbox publishers and inbox consumers run as independent hosted workers.
- **SQL Server** — Identity, Management, and Redirection use separate databases. EF Core migrations are applied by each service at startup.
- **Redis** — caches short-code mappings and stores shared ASP.NET Core Data Protection keys for the Web and Gateway.
- **MailCatcher** — included only in Development to capture registration and account emails.

The Management service allocates sequential IDs starting at zero. Those IDs are encoded in a URL-safe 64-character alphabet as case-sensitive `CHAR(8)` short codes. URL creation and its integration event are committed atomically; consumers deduplicate messages through inbox tables.

## Run locally

Requirements: .NET 10 SDK, Aspire CLI, and Docker with its container engine running.

> [!WARNING]
> Ensure that your container runtime is running before starting URL-Shortener.

From the repository root:

```powershell
aspire run
```

Open the Aspire dashboard for the assigned application endpoints. The default local gateway endpoint is `http://localhost:5000`; MailCatcher's inbox is `http://localhost:1080`. Register with an email address and follow the confirmation link captured by MailCatcher before signing in.

Management endpoints are exposed through the Gateway under `/api/urls`:

| Method | Path | Purpose |
| --- | --- | --- |
| `POST` | `/api/urls` | Create a shortened URL; send an `Idempotency-Key` header |
| `GET` | `/api/urls` | List the signed-in user's URLs |
| `GET` | `/api/urls/{id}` | Read one of the signed-in user's URLs |
| `DELETE` | `/api/urls/{id}` | Delete one of the signed-in user's URLs |

Management requests require the authenticated Identity cookie. A short code is resolved by `GET /{shortCode}`; unknown codes return 404.

## Configuration and deployment

Aspire supplies local service connection strings and dependencies. For standalone or production deployment, configure each service's connection strings (`identity`, `management`, `redirection`, and `redis` as applicable), Kafka bootstrap servers, Management's `ShortUrl:BaseAddress`, and the Web app's SMTP settings. The AppHost exposes these as `short-url-base-address` and `email-smtp-host`, `email-smtp-port`, `email-smtp-username`, `email-smtp-password`, and `email-smtp-enable-ssl` parameters. Set the public short-URL base address to the same host as the public ingress. Do not expose the Web service directly; route public traffic through the Gateway and configure trusted forwarded proxies there.

The AppHost can generate a Helm chart and Kubernetes manifests:

```powershell
aspire publish --output-path .\publish\artifacts\kubernetes
```

Set the generated chart's image parameters to images available to the cluster, provide the public hostname and TLS secret, and supply secrets through the deployment platform rather than committing them. SQL Server and Redis use persistent volume claims; configure storage capacity/class to suit the target cluster. For production, use a managed or production-grade Kafka deployment and point the services at its bootstrap address. Configure the ingress controller to terminate TLS and provide HTTP/2 and HTTP/3 support as required by the deployment.

## License and author

Copyright (c) Musab Albirair. Licensed under the GNU Affero General Public License v3.0 only; see [LICENSE](LICENSE).

Author: Musab Albirair <musabalbirair@gmail.com>
