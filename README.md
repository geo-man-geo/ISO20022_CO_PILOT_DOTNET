# ISO 20022 Co-Pilot — .NET + Angular (Dockerized)

A working **MT → ISO 20022 (pacs.008) translation & validation** co-pilot, rebuilt in
Geo's real stack — **ASP.NET Core 10** backend + **Angular** frontend — fully Dockerized.

> 🧭 This is the "portfolio-grade" version of the ISO 20022 niche project. The
> Python CLI demo was v1; this .NET + Angular version shows the production-stack
> framing banks actually hire for.

---

## ✨ What it does

Takes a **SWIFT MT103** wire-transfer message and:
1. **Parses** it into structured fields (tags :20:, :32A:, :50:, :57:, :59:, :71A:)
2. **Maps** them onto an **ISO 20022 pacs.008** structure
3. **Validates** required fields + scores "completeness" 0-100
4. **Explains** the result in plain English for ops teams

## 🧱 Stack

| Layer | Tech | Port |
|-------|------|------|
| Backend API | ASP.NET Core 10 (Web API) | 8080 |
| Frontend | Angular (standalone, signals) | 4200 |
| Infra | Docker Compose (2 services) | — |

## 🚀 Run it (with Docker)

```bash
docker compose up --build
# → open http://localhost:4200
# → API docs at http://localhost:8080/swagger
```

## 🧪 Test the API directly

```bash
curl -X POST http://localhost:8080/api/copilot/translate \
  -H "Content-Type: application/json" \
  -d '{"mt103":":20:REF202611050001\n:32A:251105USD100000\n:50:/IN01234567890\nNAME: RELIANCE INDUSTRIES\n:57:/US03845678901\nJPMORGAN CHASE N.A., NEW YORK\n:59:/US5566778899\nACME GLOBAL TRADING INC\n:71A:SHA"}'
```

## 📁 Structure

```
iso20022_dotnet/
├── API/                     # ASP.NET Core 10
│   ├── Controllers/CopilotController.cs
│   ├── Services/Iso20022Service.cs   # parse → map → validate → explain
│   ├── Models/Models.cs
│   └── Iso20022.Api.csproj
├── Web/                     # Angular app
│   └── src/app/{app.ts, app.html, app.css, copilot.service.ts}
├── Dockerfile.api
├── Dockerfile.web
├── docker-compose.yml
├── .dockerignore
└── TECH_REQUIREMENTS.md     # local-setup + docker instructions
```

## 🧠 How the engine works (the ISO 20022 core)

The `Iso20022Service` runs a 4-stage pipeline — the same 4 stages as any real
MT→MX migration tooling:
1. **Parse** — regex pulls tagged MT103 fields
2. **Map** — translate old fixed-layout fields onto named ISO 20022 fields
3. **Validate** — check required set, compute completeness
4. **Explain** — human-readable ops summary

## 🛣️ Roadmap (v2+)

- **v2 ✓ (this branch):** **RAG layer** — Qdrant vector store + OpenRouter LLM. Internal AI error messages for failed translations, grounded in ISO 20022 docs; PII-masked before any model call (Presidio-style).
- **v3:** LLM translation (translate-llm) for messy/fuzzy MT fields (RAG-grounded)
- **v4:** Rejection-explainer (pacs.002 reason codes → plain English) via the RAG explain-llm endpoint
- **v5:** Batch/API + bank payment-hub integration (STP measurement)

## 🤖 RAG — internal only (powers better error messages)

RAG in this project is **INTERNAL infrastructure — never exposed to end users.**
Its job: when the rule-based validator's template error message isn't good
enough (e.g. an unusual failure), RAG retrieves relevant ISO 20022 spec context
from Qdrant and has OpenRouter write a **better, spec-grounded error message**
the ops team can action — all PII-masked before any model call.

### How it's wired (under the hood)
- `POST /api/copilot/translate` runs the deterministic parse → map → validate
- If there are validation issues, the API calls `RagService.EnhanceErrorAsync`
  internally → embed → retrieve spec chunks from Qdrant → grounded LLM error
- If RAG is unconfigured or retrieval fails → **silently falls back** to the
  built-in template. The user only ever sees the improved error, never RAG.

### Config (see `.env.example` — only OPENROUTER_API_KEY + QDRANT are strictly required)
- `OPENROUTER_API_KEY` (LLM + embeddings)
- `OPENROUTER_MODEL`, `OPENROUTER_EMBED_MODEL` (defaults provided)
- `QDRANT_URL` / `QDRANT_CLUSTER_ID` / `QDRANT_API_KEY` (your hosted Qdrant cluster)
- `QDRANT_COLLECTION` (defaults to `iso20022_spec`), `QDRANT_VECTOR_SIZE` (default 1536)

### Seeding the vector store
To give RAG grounding, ingest ISO 20022 spec text. There is no public endpoint; do
it at startup or via a one-off internal call (e.g. in Program.cs or a seed job):
```
TextChunker.Chunk(specText) → RagService.IngestAsync(chunks)  // internal only
```

## ⚠️ Disclaimer
Educational demo / prototype — not production payment software. Field coverage is
a simplified subset of the real pacs.008 schema. Not affiliated with SWIFT or ISO.