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

- **v2 ✓ (this branch):** **RAG layer** — ChromaDB vector store + OpenRouter LLM. "Ask the spec" Q&A grounded in ISO 20022 docs; PII-masked before any model call (Presidio-style).
- **v3:** LLM translation (translate-llm) for messy/fuzzy MT fields (RAG-grounded)
- **v4:** Rejection-explainer (pacs.002 reason codes → plain English) via the RAG explain-llm endpoint
- **v5:** Batch/API + bank payment-hub integration (STP measurement)

## 🤖 RAG — how to use it

RAG requires two things configured (set as env vars — see `.env.example`):
- `OPENROUTER_API_KEY` (LLM + embeddings)
- ChromaDB (auto-started by docker compose as the `chroma` service)

### API endpoints added
```
POST /api/rag/ingest   { text, chunkSize?, overlap? }  → chunk+embed+store in Chroma
POST /api/rag/ask      { question, topK? }             → grounded answer + context
```

### End-to-end flow
1. `POST /api/rag/ingest` with ISO 20022 spec text → chunks embedded into ChromaDB
2. `POST /api/rag/ask` "What's the difference between pacs.008 and pacs.002?"
3. API embeds the question → retrieves top-K spec chunks from Chroma → builds a
   **grounded prompt** → OpenRouter answers → returns answer **+ the context used**
4. **PII-safe:** every external call is PII-masked first (`PiiGuard`) — the LLM
   never sees real account numbers/names.

### UI
The Angular app has an **"Ask the spec"** box with sample questions (Q1/Q2/Q3).

## ⚠️ Disclaimer
Educational demo / prototype — not production payment software. Field coverage is
a simplified subset of the real pacs.008 schema. Not affiliated with SWIFT or ISO.