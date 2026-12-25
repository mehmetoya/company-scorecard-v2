# Conventions

> Yalnız gerçek kurallar: her kural ya araçla zorlanır (tercih edilen) ya da review'da kontrol edilir.

## Language
- Chat language (interviews, sessions): Türkçe (`tr`)
- Document language (docs/, specs, plans, ADRs, review and verify reports): Türkçe (`tr`)
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: İngilizce. Domain tipleri `docs/domain.md`
  sözlüğünü izler (Quote, QuoteRevision, Job, RevenueLine, Expense, Target, Collection, Period, Money).
- Arayüz metinleri: Türkçe, tek bir kaynak dosyasında (`web/` içinde), kod içine gömülmez.
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.

## Language & framework versions

| Bileşen | Sürüm |
|---|---|
| .NET SDK / runtime | 10 (LTS), C# 14 — `global.json` ile pinlenir |
| ASP.NET Core | 10, Minimal API |
| EF Core + Npgsql | 10 |
| CQRS | `Mediator` (martinothamar, MIT, source-generated) — MediatR değil (ticari lisans) |
| Doğrulama | FluentValidation |
| Kimlik | ASP.NET Core Identity + JWT + Google/Microsoft OAuth |
| Excel | ClosedXML |
| PostgreSQL | 18 (Docker) |
| Redis | 8 (Docker) |
| Gözlemlenebilirlik | OpenTelemetry .NET SDK + Grafana LGTM (Docker) |
| Node | 24 LTS, pnpm (corepack) |
| Frontend | React 19, TypeScript 5 (strict), Vite, TanStack Query, React Hook Form + Zod |
| Test | xUnit v3, Testcontainers, ArchUnitNET, Vitest + React Testing Library + MSW, k6 (Docker) |

Kesin patch sürümleri walking skeleton'da pinlenir. UI bileşen kütüphanesi ilk ekran spec'inde seçilir.

## Naming
- C#: standart .NET isimlendirmesi; dosya başına bir tip; `XxxCommand`, `XxxQuery`, `XxxHandler`, `XxxValidator`.
- TypeScript: `camelCase`; bileşenler `PascalCase.tsx`.
- Veritabanı: `snake_case` (EFCore.NamingConventions).
- Test adları: `Unit_Scenario_Expected`.

## Error handling
- Beklenen kural ihlalleri `Result` tipiyle döner; exception yalnız beklenmeyen hatalar içindir.
- API hataları RFC 9457 ProblemDetails: doğrulama 400 (alan hatalarıyla) · kural ihlali 409/422 ·
  başka kiracının kaynağı **404** (403 değil, varlık sızdırılmaz) · yetkisiz rol 403 · beklenmeyen 500
  (genel mesaj + `traceId`).
- Stack trace, SQL, iç tip adları ve production'da hata detayı istemciye hiçbir zaman gitmez.

## Data rules
- **Para:** C#'ta `decimal` + `Money` value object; PostgreSQL'de `numeric(18,2)`; kuruş hassasiyeti 2 hane. `double`/`float` ile para yasaktır.
- **API'de para:** JSON'da string (`"12500.00"`). Frontend tutarla hesap yapmaz; yalnız gösterir ve gönderir. Girişler bin ayracıyla, kuruşsuz varsayılan.
- **Dağıtım yuvarlaması:** taksit tutarı aşağı yuvarlanır, kalan kuruş son satıra eklenir (BR-12).
- **Dönem:** `Period` value object, `YYYY-MM`.
- **Zaman:** anlar UTC `timestamptz`; vade ve tahsilat tarihi `DateOnly`; kurum saat dilimi kurum ayarı (varsayılan `Europe/Istanbul`), GECİKTİ onunla hesaplanır.
- **Saat kaynağı:** yalnız enjekte edilen `TimeProvider`; `DateTime.Now`/`UtcNow`/`Today` yasak.
- **Kimlik:** birincil anahtar UUID v7; insan okunur kimlik (`TKF-…`, `İŞ-…`) ayrı alan, kiracı içinde benzersiz.

## Known traps
- EF global query filter'da tenant id bir sabite/closure'a yakalanırsa model önbelleği yüzünden bütün isteklerde ilk tenant kullanılır — filtre DbContext'in instance property'sini okur (`_tenantContext.TenantId`) — from bootstrap.
- `FromSqlRaw`, `ExecuteSqlRaw`, `IgnoreQueryFilters` tenant filtresini atlar — yalnız izin listesinde, mimari test yakalar — from bootstrap.
- Tenant içermeyen Redis anahtarı komşu kiracıya sızdırır — anahtar yalnız `CacheKeys` fabrikasıyla — from bootstrap.
- `decimal` JSON'a number olarak giderse JS'de hassasiyet kaybolur — `Money` string olarak serileşir, converter testi yazılır — from bootstrap.
- `DateTime.Now`/`Today` sunucu saat dilimini kullanır, ay sınırında GECİKTİ yanlış çıkar — `TimeProvider` + kurum saat dilimi — from bootstrap.
- `dotnet test` (Microsoft.Testing.Platform) bilinmeyen argümanı sessizce yutup 0 test koşabilir — check, koşan test sayısının 0 olmadığını doğrular — from bootstrap.
- Mediator (martinothamar) kısıtlı open-generic pipeline behavior'ı kısıta uymayan mesaja uygulamaz: `Result<>` dönmeyen bir mesaj doğrulama, RBAC ve kiracı kontrolünü sessizce atlar — her mesaj `Result<>` döner ve tam bir erişim özniteliği (`AllowRoles` / `AllowAnonymousMessage`) taşır, mimari test doğrular — from spec 0001 review (A-3).
- EF ile oku-artır-kaydet sayacı eşzamanlı isteklerde artış kaybeder (kilit, kota, limit delinir) — sayaç tek koşullu `ExecuteUpdate(x => x + 1)` ile değişir, sınır aynı `WHERE`'de — from spec 0002 review (H-1).
- Identity e-postayı `Normalize().ToUpperInvariant()` ile eşler; kendi anahtarını `ToLowerInvariant` ile üreten kod farklı bir eşdeğerlik kurar (`ſ`→`S` hesabı bulur, anahtar farklı) — e-posta anahtarı yalnız `ILookupNormalizer.NormalizeEmail` ile — from spec 0002 review (H-2).
- Rezervasyon/sayaç deseninde kapanış adımı istek iptal token'ıyla çalışırsa, istemci bağlantıyı kesince yarım kalır (sayaç süresiz dolu) — rezervasyondan sonrası `CancellationToken.None` ile kapanır, kapanmayan rezervasyonun süre sınırı olur — from spec 0002 review round 2 (H-1).
- Başarılı kapanış sayaç satırını siliyorsa, o anda süren paralel istek satırı bulamaz; "satır yok"u
  "sınır dolu" saymak yanlış ret üretir — ret yalnız dolu/kilitli satır okunarak verilir, satır yoksa
  yeniden denenir — from B-22.
- `ToLowerInvariant` Türkçe `I`/`İ`'yi yanlış katlar (`"İ"` olduğu gibi kalır, `"I"` → `i`):
  "ILGAZ" ile "ılgaz" farklı, "İZMİR" ile "izmir" farklı anahtar olur — Türkçe
  metin anahtarı (müşteri unvanı, arama) yalnız `TurkishText.Fold` ile (tr-TR kültürü, `Trim`),
  `LIKE` desenine giden kullanıcı metni `TurkishText.ContainsPattern` ile kaçışlanır (`%`, `_`, `\`)
  — from spec 0003 build.
- EF Core, izlenen bir üst varlığın koleksiyonuna eklenen ve anahtarı önceden atanmış (UUID v7)
  çocuğu yeni değil var olan sayar ve `UPDATE` üretir (0 satır → `DbUpdateConcurrencyException`) —
  uygulamanın atadığı anahtarlar `ValueGeneratedNever()` ile eşlenir — from spec 0003 build.
- Ortak (scoped) DbContext'te kaydeden bir sayaç, o anda bekleyen bütün değişiklikleri de kaydeder; sonraki
  adım başarısız olursa yarım iş kalır (kazanılmış ama işi olmayan teklif) — ortasında numara alınan
  bir komutta sayaç kendi kısa ömürlü DbContext'iyle çalışır (`JobNumbers`) — from spec 0005 plan (R-3).
- "Eksik ayı ekle" kuralı kullanıcının bilerek çıkardığı satırı geri getirir — neyin var olduğuna değil,
  nereye kadar planlandığına bakılır (`Job.PlannedThrough`) — from spec 0005 plan (R-1).
- TanStack Query açık bir formun altında sorguyu yeniden okur (bağlantı dönünce): alanlar açılışta kopyalanıp
  sürüm canlı sorgudan alınırsa eski satırlar yeni sürümle gider, sunucu 409 vermeden başkasının
  değişikliğini ezer — alanlar açılışta kopyalanıyorsa sürüm de aynı kopyadan gelir
  (`const [job] = useState(opened)`); onay penceresi de açıldığı kaydı taşır — from spec 0005 review (M-1).
- `UseExceptionHandler` 500 yanıtını yazmadan önce başlıkları temizler; istek başında konan güvenlik başlığı tam hatada
  kaybolur — güvenlik başlıkları `Response.OnStarting` içinde yazılır — from spec 0009 plan (R-15).
- Aynı sekmede adresin yalnız `#` parçası değişirse tarayıcı sayfayı yeniden yüklemez; sayfa eski bağlantının verisini
  göstermeye devam eder — parçadan okuyan sayfa `hashchange` dinler ve durumunu sıfırlar — from spec 0009 plan (R-14).
- İstemcinin gönderdiği anahtara göre tutulan sayaç, uydurma anahtarlarla belleği doldurur — anahtar sayacı yalnız kayıt
  bulunduktan sonra ve kaydın kimliğiyle artar, öncesini IP sınırı korur — from spec 0009 plan (R-8).
- Excel'de `=`, `+`, `-`, `@` ile başlayan hücre formül enjeksiyonudur — içe aktarımda metin olarak saklanır, dışa verilirken etkisizleştirilir — from bootstrap.

## Enforced by tooling
- Nullable reference types açık, `TreatWarningsAsErrors` açık, .NET analizörleri (`AnalysisLevel latest-recommended`), `dotnet build -warnaserror`, `dotnet format --verify-no-changes`; NuGet denetimi restore'da (bilinen açıklı paket build'i kırar).
- `pnpm typecheck` (`tsc --noEmit`, strict + `noUncheckedIndexedAccess`), `pnpm lint` (ESLint, uyarı sıfır), `pnpm format:check` (Prettier).
- Mimari testler (ArchUnitNET, `tests/Scorecard.Architecture.Tests`): `docs/architecture.md` "Forbidden dependencies" 1–6.
- Bağımlılık taraması: `dotnet list package --vulnerable --include-transitive` ve `pnpm audit --prod` (`audit` step'i, full).
- Hepsi `scripts/check` içinde koşar: fast profil build → format → test-unit → web-install → web-typecheck → web-lint → web-test; full profil bunlara `integration` (Testcontainers PostgreSQL) ve `audit` ekler. `load` (k6) karne verisi gelince açılır.
