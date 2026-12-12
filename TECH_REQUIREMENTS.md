# ISO 20022 Co-Pilot (.NET + Angular) — Technical Requirements & Local Setup

## 🖥️ What you need on your local machine

| Tool | Version | Why | Check |
|------|---------|-----|-------|
| **Docker Desktop** | v24+ (any recent) | Runs the whole stack in containers | `docker --version` |
| **Docker Compose** | v2 (bundled with Docker Desktop) | Orchestrates API + frontend | `docker compose version` |
| **git** | any | Clone/push the repo | `git --version` |
| *(optional)* **VS Code** | any | Edit code | — |

**You do NOT need to install .NET SDK or Node/Angular locally** — Docker handles all of that inside containers. Your Mac only needs Docker.

## 🧩 The stack inside the containers

| Container | Tech | Port | Role |
|-----------|------|------|------|
| **api** | ASP.NET Core 10 (Web API) | 8080 (internal 80) | MT103 parser → pacs.008 mapper → validator engine |
| **web** | Angular (standalone) | 4200 | Browser UI cracking the MT103 input |

## 🔗 Architecture

```
Browser ──▶ Angular (web :4200)
               │  POST http://localhost:8080/api/copilot/translate
               ▼
         ASP.NET Core API (api :80)
               │
               ▼
         Iso20022Service:
           Parse(MT103) → Map(pacs.008) → Validate() → Explain()
```

## 🐳 Docker structure (root level)

```
iso20022_dotnet/
├── API/                     # ASP.NET Core 10 project (already created)
│   ├── Controllers/CopilotController.cs
│   ├── Services/Iso20022Service.cs
│   ├── Models/Models.cs
│   └── Iso20022.Api.csproj
├── Web/                     # Angular app (to be generated)
├── Dockerfile.api           # multi-stage: build SDK → runtime image
├── Dockerfile.web           # multi-stage: node build → nginx serve
├── docker-compose.yml       # runs both services
└── README.md
```

## ⚙️ Config notes

- **API CORS** is open (`AllowAnyOrigin`) so Angular (different port) can call it in dev.
- **API listens on port 80 inside the container**; compose maps it to `8080` on the host.
- **Angular** builds to static files served by **nginx** inside the container on port `80`; compose maps to `4200`.
- The Angular app must call the API at `http://localhost:8080/api/copilot/translate` (or via a proxy config — we'll use the direct URL for simplicity).

## 🏃 Commands to run it once dockerized

```bash
docker compose build      # build images
docker compose up -d      # start both
# open http://localhost:4200
docker compose logs -f    # watch logs
docker compose down       # stop
```

## ✅ Source layout decision (important!)
The GitHub repo root will hold BOTH stacks:
- Python demo (already live)... actually — we will push the **.NET+Angular** version as the primary code, and keep the Python CLI engine as a reference only.