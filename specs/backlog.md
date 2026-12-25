# Backlog — deferred findings

Findings triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7) — a human's, or `auto` by the Approvals rule (a Low/Info finding still reported after
fix-2 lands here with `Deferred by: auto`). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name, or auto>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-1** — Gerçekleşme esası: tahakkuk (hak ediş) esası kurum parametresi olsun mu? — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1 nakit esasıyla sabit; pilot geri bildirimiyle karar ver — Deferred by: human, 2026-12-20, pilot verisi yok
- **B-2** — Ay kapanışı kilidi: geçmiş ay kilitlensin mi? v1 serbest + EventLog (BR-14) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: pilotun 4 haftasından sonra düzeltme sıklığına bakarak karar ver — Deferred by: human, 2026-12-20, pilot belirleyecek
- **B-3** — Ek hedef metrikleri (yeni iş sayısı, marj, tahsilat oranı) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1 yalnız tahsil edilen gelir; v2 planlamasında ele al — Deferred by: human, 2026-12-20, v1 kapsamı dışı
- **B-4** — KDV dahil/brüt gösterim tercihi kurum parametresi olsun mu? — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1 KDV hariç sabit (BR-9) — Deferred by: human, 2026-12-20, pilot talebi yoksa gerek yok
- **B-5** — Fiyatlama modeli (kurum başı sabit mi, kullanıcı başı mı) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: satış kararı; koda etkisi yok — Deferred by: human, 2026-12-20, ürün dışı karar
- **B-6** — Public onayın hukuki değeri: sözleşme şartlarına bağlanması için hukuk görüşü — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1'de BR-16 metni; pilot öncesi hukuk görüşü al — Deferred by: human, 2026-12-20, hukuk + satış kararı
- **B-7** — Rate limit eşikleri ve token ömrünün kalibrasyonu (`docs/security.md` başlangıç değerleri) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: pilotta 429 oranını izle, meşru müşteri kesiliyorsa gevşet — Deferred by: human, 2026-12-20, pilot verisi gerekli
- **B-8** — Refresh token her kullanımda rotasyonu yok (`docs/security.md`); çalınan token 14 gün geçerli — Source: spec 0001, review round 1 (src/Scorecard.Application/Identity/Refresh.cs:21) — Severity: Medium
  — Recommendation: spec 0002'de her refresh'te eskiyi iptal et, yeni cookie yaz; yeniden kullanım tespitiyle birlikte — Deferred by: Mehmet Oya, 2026-12-20, 0002 olmadan production yok
- **B-9** — Logout isteği başarısız olursa sayfa yenilenince eski oturum geri gelir — Source: spec 0001, review round 1 (web/src/api/client.ts:108) — Severity: Low
  — Recommendation: başarısız çıkışı bildir/yeniden dene ya da açılışta otomatik refresh'i atla; spec 0002 — Deferred by: Mehmet Oya, 2026-12-20, nadir yol, dev-only sürüm
- **B-10** — Karne `DaysOverdue` sabit 0, gecikme kuralı `Period < month` geçici — Source: spec 0001, review round 1 (src/Scorecard.Application/Scorecard/GetScorecard.cs:81) — Severity: Info
  — Recommendation: tahsilat/gelir satırı spec'i gerçek vade tarihiyle değiştirsin — Deferred by: Mehmet Oya, 2026-12-20, bu dilimde veri yok
- **B-11** — API'ye hiç ulaşılamazsa (proxy 502, boş gövde) S-6 hata ekranında destek kodu boş kalıyor — Source: spec 0001, VERIFY round 1 (web/src/pages/ScorecardPage.tsx) — Severity: Low
  — Recommendation: traceId yoksa "kodsuz" metni göster ya da istemci korelasyon kimliği üret — Deferred by: Mehmet Oya, 2026-12-20, yalnız dev'de görülüyor
- **B-12** — `TenantQueryFilterTests::OtherTenantEntity_IsNotFound` filtre yokken de geçiyor; DevSeed idempotency guard'ı aynı filtreden okuyor — Source: spec 0001, VERIFY round 1 (tests/Scorecard.Api.IntegrationTests/TenantQueryFilterTests.cs) — Severity: Low — **Closed:** spec 0003 (`TenantQueryFilterTests`, `ArchitectureTests::EveryTenantOwnedEntity_HasQueryFilter`; süzgeç kapatılınca 9 test kırmızı)
  — Recommendation: ilk tenant-owned tablo spec'inde "komşu satır var" ön koşul assert'i ekle; seed guard'ı filtreden bağımsız yap — Deferred by: Mehmet Oya, 2026-12-20, kardeş testler kırmızıya dönüyor, AC-5 kanıtlı
- **B-13** — Ters vekil arkasında istemci IP'si: giriş hız sınırı `RemoteIpAddress` kullanıyor; vekil arkasında herkes tek sayaçta — Source: spec 0002, plan risk R-5 — Severity: Medium
  — Recommendation: production dağıtım spec'inde `ForwardedHeaders`, yalnız güvenilir vekil listesiyle; IPv6 istemciler /64 önekine göre bölümlenir (spec 0002 review round 1, L-2) — Deferred by: Mehmet Oya, 2026-12-20, dağıtım topolojisi henüz yok
- **B-14** — Kimlik deposu tabloları temizlenmiyor: `login_throttle` her yeni e-posta için (var olmayanlar dahil) satır açar, `refresh_tokens` her yenilemede satır ekler — Source: spec 0002, review round 1, L-4 (src/Scorecard.Infrastructure/Identity/LoginThrottle.cs, RefreshTokenStore.cs) — Severity: Low
  — Recommendation: periyodik temizlik: kilidi bitmiş ve `LockoutDuration`'dan eski throttle satırları, `expires_at` geçmiş refresh satırları — Deferred by: Mehmet Oya, 2026-12-20, bugün bir kriteri etkilemiyor
- **B-15** — Eşzamanlı girişte henüz sonuçlanmamış denemeler de hatalı sayılıyor; 4 gerçek hatayla kilit oluşabilir — Source: spec 0002, review round 2, L-2 (src/Scorecard.Infrastructure/Identity/LoginThrottle.cs) — Severity: Low
  — Recommendation: deneme ve hata sayımını ayrı kolonlarda tut; böylece max'ın altında kapanmamış rezervasyonlar da düşülür (review round 3, L-1) ve A-3 metni ile `LoginThrottle` yorumu gerçek davranışla hizalanır — Deferred by: Mehmet Oya, 2026-12-20, güvenli yönde, 15 dk ile sınırlı; aynı dokunuşta kilidin açılma olayı, sayaç o anda paralel isteklerle dolsa da kaydedilir ve doğru ile yanlış parolaların karıştığı paralel test eklenir (B-22 review, L-1 ve I-1)
- **B-16** — Tarayıcı depolaması engelliyse oturum en geç 15 dk'da ve her sayfa yenilemede biter — Source: spec 0002, review round 2, L-3 (web/src/api/client.ts) — Severity: Low
  — Recommendation: depolama atıyorsa sekme içi bellek bayrağına geç; açılıştaki güvenli varsayılan kalsın — Deferred by: Mehmet Oya, 2026-12-20, niş ortam, bilinçli güvenli taraf
- **B-17** — Giriş kapanışının `CancellationToken.None` ile yapıldığını doğrudan doğrulayan test yok; yalnız 15 dk sonraki sıfırlama test ediliyor — Source: spec 0002, review round 3, L-2 (src/Scorecard.Application/Identity/Login.cs) — Severity: Low
  — Recommendation: `LoginCommandHandler` birim testi: sahte `ILoginThrottle`, `FindByCredentialsAsync` sırasında token iptal edilir, `RecordFailureAsync` iptal edilmemiş token ile çağrılmalı; aynı dokunuşta `closing` değişkeni rezervasyonun hemen altına taşınır (round 3, I-1); ayrıca `RefreshTokenStore.StillAliveAsync` (round 1 L-1 düzeltmesi) için regresyon testi (verify round 1, I-1) — Deferred by: Mehmet Oya, 2026-12-20, kod doğru, backstop test edilmiş
- **B-18** — R-6 "yenileme ve çıkış giriş hız sınırına sayılmaz" kuralının testi yok; refresh ucu login politikasına sokulsa testler yeşil kalır — Source: spec 0002, verify round 1, L-3 (src/Scorecard.Api/Http/LoginRateLimit.cs, AuthEndpoints.cs) — Severity: Low
  — Recommendation: `LimitedApi(1, …)` ile limit dolduktan sonra refresh ve logout'un 429 almadığını assert eden entegrasyon testi — Deferred by: Mehmet Oya, 2026-12-20, davranış gözlemde doğru, AC-6 metninde yok
- **B-19** — S-2 düğme ekindeki bölünmez boşluk düz boşluğa dönerse ("Giriş yap— 20 sn") hiçbir test yakalamıyor; jest-dom boşluğu normalleştirir, jsdom flex yapmaz — Source: spec 0002, verify round 2, L-1 (web/src/strings.tr.ts) — Severity: Low
  — Recommendation: `expect(strings.login.waitSuffix(3)).toBe('\u00a0— 3 sn')` ya da ek span'inde `toHaveTextContent(…, { normalizeWhitespace: false })` — Deferred by: Mehmet Oya, 2026-12-20, davranış bugün doğru ve ekran görüntüsüyle kanıtlı
- **B-21** — Bozuk istek gövdesi (geçersiz Guid, bozuk JSON) POST/PUT `/api/quotes` için geliştirme ortamında 500 dönüyor; production'da 400 ProblemDetails beklenir, kanıtlanmadı — Source: spec 0003, VERIFY round 1, I-1 (src/Scorecard.Api/Endpoints/QuoteEndpoints.cs) — Severity: Info
  — Recommendation: Production ortamında bozuk gövdenin 400 ProblemDetails (`code`) döndüğünü assert eden entegrasyon testi; gerekirse `ThrowOnBadRequest` kapalı ve bağlama hatası ProblemDetails'e eşlenir — Deferred by: Mehmet Oya, 2026-12-25, veri sızıntısı yok, yalnız dev davranışı
- **B-24** — Kurumda başka Sahip ya da Satış yoksa "Sorumluyu değiştir" penceresinde seçilecek kimse yoktur; Kaydet yine "Yeni sorumluyu seçin." der — Source: spec 0004, review round 1, I-1 (web/src/components/AssignQuoteDialog.tsx) — Severity: Info
  — Recommendation: liste boşsa "Devredilebilecek başka kullanıcı yok." metnini göster, Kaydet'i kapat — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; veri etkilenmiyor
- **B-25** — Kaydetme başarısız olunca (409) `disabled` olan Kaydet klavye odağını düşürür; pencere kapanıp açılınca eski sürüm kaldığı için sayfa yenilenene kadar yine 409 gelir. Sorumlu penceresinde görüldü, Sonuçlandır penceresi aynı kalıbı kullanıyor; işin tamamlama ve iptal onayında da odak `body`'ye düşüyor — Source: spec 0004, VERIFY round 1, L-1 ve I-1 (web/src/components/AssignQuoteDialog.tsx, CloseQuoteDialog.tsx, web/src/pages/QuotePipelinePage.tsx); spec 0005, VERIFY round 1, L-3 (web/src/components/JobPlanPanel.tsx, ConfirmDialog.tsx) — Severity: Low
  — Recommendation: hatada odağı uyarıya ya da ilk alana ver; 409'da teklif (iş panelinde iş) sorgularını geçersiz kıl — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; mesaj sayfayı yenilemeyi söylüyor, kimse takılmıyor
- **B-28** — Açık form, alanlarını açılışta kopyalar ama kaydederken sürümü canlı sorgudan alır: bağlantı dönünce sorgu yeniden okunursa eski alanlar yeni sürümle gider ve başkasının revizyonunu 409 almadan ezer (0005 M-1 kalıbı, spec 0003'ten beri). Ayrıca müşteri listesi yüklenemezse teklif formu boş liste gösterir — Source: spec 0005, review round 1, L-1 (web/src/pages/RevisionPage.tsx:32-36,64-65; web/src/pages/QuoteFormPage.tsx:136; web/src/components/AssignQuoteDialog.tsx) — Severity: Low
  — Recommendation: sürümü alanlarla aynı kopyadan al (`const [quote] = useState(opened)`), `onlineManager` ile yeniden bağlanma testi yaz; müşteri listesi hatasını alanın altında söyle (`JobFormPage` gibi); `QuoteFormPage` iki sorun için de kontrol edilir (taslak düzenleme sürümü ve müşteri listesi); `AssignQuoteDialog` (spec 0004) sürüm kalıbı için kontrol edilir — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; spec 0003 kodu, 0005'in kapsamı dışında
- **B-30** — Menü, bölümün alt sayfalarında bölümü seçili göstermiyor: `/isler/yeni` ve `/isler/:id/plan` sayfalarında "İşler ve Gelir", `/teklifler/yeni` sayfasında "Teklif Hattı" vurgulanmıyor; mockup S-3 ve S-5 vurguluyor — Source: spec 0005, VERIFY round 1, I-1 (web/src/components/Sidebar.tsx:51, `end`) — Severity: Info
  — Recommendation: `end` yalnız Karne (`/`) bağlantısında kalsın; alt sayfalarda `aria-current` doğrulayan bir `Sidebar` testi yaz — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; gezinme çalışıyor, yalnız görünüm
