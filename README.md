# company-scorecard-v2

**Şirket Karnesi** — KOBİ'ler için çok kiracılı karne: teklif → iş → gelir planı → tahsilat → hedef.
Built with ANEW v2.3.2 — the rules are in AGENTS.md.

## Lokal çalıştırma (geliştirme)

Gerekenler: .NET SDK 10, Node 24 (corepack açık), Docker.

```sh
cp .env.example .env          # değerleri doldurun; .env repoya girmez
docker compose up -d --wait   # PostgreSQL 18
set -a; . ./.env; set +a      # bağlantı dizesi, JWT anahtarı ve seed parolası ortama
dotnet run --project src/Scorecard.Api          # http://localhost:5080 — açılışta migration + seed
corepack pnpm --dir web install && corepack pnpm --dir web dev   # http://localhost:5173
```

Seed (yalnız Development): **Boreas Mühendislik A.Ş.** ve **Kuzey Enerji A.Ş.**, her birinde dört
rol; kullanıcılar `src/Scorecard.Infrastructure/Seeding/DevSeed.cs` içinde, parolaları `.env`'deki
`Seed__Password`. Bu sürüm production'a çıkmaz (spec 0001; giriş sertleştirmesi spec 0002).

## Doğrulama

```sh
./scripts/check --fast   # iç döngü: build, format, birim + mimari, web typecheck/lint/test
./scripts/check          # tam sözleşme: + entegrasyon (Docker) ve bağımlılık taraması
```
