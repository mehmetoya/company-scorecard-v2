# Security

> Her plan ve review'ın uyması gereken temel kurallar. Kaynak: brief §9 + bootstrap kararları.
> Hassas alanlar: `docs/domain.md` "Sensitive areas".

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Geliştirmede `dotnet user-secrets`, ortamlarda ortam değişkenleri. Ortam konfigürasyonları ayrıdır.

## Input & output
- Her komut ve sorgu FluentValidation'dan geçer (pipeline'ın ilk adımı). Sorgular parametreli (EF Core); ham SQL yalnız izin listesinde.
- Güvenlik başlıkları: HSTS, sıkı CSP, `frame-ancestors 'none'`, `X-Content-Type-Options: nosniff`, public uçlarda `Referrer-Policy: no-referrer`. Her yerde TLS.
- CORS yalnız SPA origin'ine izin verir.
- Hatalar ProblemDetails; production'da hata detayı, stack trace, SQL dönmez (`docs/conventions.md`).
- Başka kiracının kaynağı her uçta **404** döner (403 değil) — BOLA/IDOR.
- Excel içe aktarımı: yalnız `.xlsx`, ≤5 MB, ≤5.000 satır; içerik doğrulanır; formül hücreleri metin olarak saklanır (formül enjeksiyonu).
- Log'a ve izlere parola, token, tam e-posta yazılmaz; public token URL'de maskelenir.

## AuthN / AuthZ
- **Varsayılan: reddet.** Her uç kimlik doğrulama ister; tek istisna `Scorecard.PublicQuotes` (`/public/*`), token ile.
- **Tenant çözümleme:** v1'de yalnız JWT claim'i. Kiracı bağlamı olmadan sorgu çalışmaz (EF global filtre).
- **Parola:** Identity varsayılan hash'i (PBKDF2-SHA512); en az 10 karakter, karakter türü zorunluluğu yok (NIST 800-63B).
- **Access token:** JWT, 15 dk, istemcide bellekte.
- **Refresh token:** 14 gün, `HttpOnly; Secure; SameSite=Strict` cookie; her kullanımda rotasyon; DB'de hash; yeniden kullanımda token ailesi iptal.
- **Hesap kilidi:** 5 başarısız girişte 15 dk.
- **RBAC** pipeline'da zorunlu; matris (v1):

| Rol | Teklif | İş / Gelir | Gider | Hedef | Karne |
|---|---|---|---|---|---|
| Sahip | tümü | tümü | tümü | yaz | tümü |
| Satış | kendi teklifleri | okuma | — | — | okuma |
| Finans | okuma | tahsilat işler | tümü | — | okuma |
| Görüntüleyici | — | — | — | — | okuma |

- **Public teklif bağlantısı:** 256-bit rastgele token, DB'de yalnız SHA-256 hash'i; tek teklife bağlı; ömür 21 gün; onaydan sonra salt okunur; görüntüleme ve onay IP + zaman damgasıyla EventLog'a; onay kaydı değiştirilemez (BR-10, BR-16).
- **Rate limit** (konfigürasyondan, pilotla kalibre edilir; aşımda 429 + `Retry-After`):

| Uç | Limit |
|---|---|
| Public uç | IP başına 20 istek/dk; token başına 200 istek/gün |
| Public onay POST'u | token başına 5 istek/saat |
| Login | IP başına 10 istek/dk + hesap kilidi |
| İç API | kullanıcı başına 300 istek/dk |

- **Güvenlik olayları** EventLog'a: başarısız girişler, yetki ihlali denemeleri, public uç anomalileri (A09).

## Dependencies
- Yeni paket plan'da gerekçesiyle yazılır; plan onayı paketin onayıdır.
- Kontrol: lisans MIT / Apache-2.0 / BSD (ticari veya copyleft lisans yok), bakım durumu (son 12 ayda sürüm), bilinen CVE.
- `dotnet list package --vulnerable` ve `pnpm audit --prod` full profilde koşar (ağ gerektirir).

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
