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
- **B-10** — Karne `DaysOverdue` sabit 0, gecikme kuralı `Period < month` geçici — Source: spec 0001, review round 1 (src/Scorecard.Application/Scorecard/GetScorecard.cs:81) — Severity: Info
  — Recommendation: tahsilat/gelir satırı spec'i gerçek vade tarihiyle değiştirsin — Deferred by: Mehmet Oya, 2026-12-20, bu dilimde veri yok
- **B-13** — Ters vekil arkasında istemci IP'si: giriş hız sınırı `RemoteIpAddress` kullanıyor; vekil arkasında herkes tek sayaçta — Source: spec 0002, plan risk R-5 — Severity: Medium
  — Recommendation: production dağıtım spec'inde `ForwardedHeaders`, yalnız güvenilir vekil listesiyle; IPv6 istemciler /64 önekine göre bölümlenir (spec 0002 review round 1, L-2) — Deferred by: Mehmet Oya, 2026-12-20, dağıtım topolojisi henüz yok
- **B-24** — Kurumda başka Sahip ya da Satış yoksa "Sorumluyu değiştir" penceresinde seçilecek kimse yoktur; Kaydet yine "Yeni sorumluyu seçin." der — Source: spec 0004, review round 1, I-1 (web/src/components/AssignQuoteDialog.tsx) — Severity: Info
  — Recommendation: liste boşsa "Devredilebilecek başka kullanıcı yok." metnini göster, Kaydet'i kapat — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; veri etkilenmiyor
- **B-25** — Kaydetme başarısız olunca (409) `disabled` olan Kaydet klavye odağını düşürür; pencere kapanıp açılınca eski sürüm kaldığı için sayfa yenilenene kadar yine 409 gelir. Sorumlu penceresinde görüldü, Sonuçlandır penceresi aynı kalıbı kullanıyor; işin tamamlama ve iptal onayında da odak `body`'ye düşüyor — Source: spec 0004, VERIFY round 1, L-1 ve I-1 (web/src/components/AssignQuoteDialog.tsx, CloseQuoteDialog.tsx, web/src/pages/QuotePipelinePage.tsx); spec 0005, VERIFY round 1, L-3 (web/src/components/JobPlanPanel.tsx, ConfirmDialog.tsx) — Severity: Low
  — Recommendation: hatada odağı uyarıya ya da ilk alana ver; 409'da teklif (iş panelinde iş) sorgularını geçersiz kıl — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; mesaj sayfayı yenilemeyi söylüyor, kimse takılmıyor
- **B-26** — Karne serisinde ay adları büyük harf ve kalın ("TEMMUZ"), mockup'ta "Temmuz"; üst çubuktaki Çıkış düğmesi 36 px (hedef 44 px) — Source: spec 0007, VERIFY round 1, I-1 ve I-3 (web/src/pages/ScorecardPage.tsx, web/src/components/AppShell.tsx) — Severity: Info
  — Recommendation: ikisini tek görünüm düzeltmesinde topla — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; bu spec'ten önce de böyleydi
- **B-27** — Karne'nin hata başlığı ("Sunucuya ulaşılamadı") `div`; Teklif Hattı ve mockup `h2` kullanıyor, ekran okuyucu başlık listesinde görmez — Source: spec 0011, VERIFY round 1, I-4 (web/src/pages/ScorecardPage.tsx, `Failed`) — Severity: Info
  — Recommendation: başlığı `h2` yap — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; bu spec'ten önce de böyleydi
- **B-28** — Açık form, alanlarını açılışta kopyalar ama kaydederken sürümü canlı sorgudan alır: bağlantı dönünce sorgu yeniden okunursa eski alanlar yeni sürümle gider ve başkasının revizyonunu 409 almadan ezer (0005 M-1 kalıbı, spec 0003'ten beri). Ayrıca müşteri listesi yüklenemezse teklif formu boş liste gösterir — Source: spec 0005, review round 1, L-1 (web/src/pages/RevisionPage.tsx:32-36,64-65; web/src/pages/QuoteFormPage.tsx:136) — Severity: Low
  — Recommendation: sürümü alanlarla aynı kopyadan al (`const [quote] = useState(opened)`), `onlineManager` ile yeniden bağlanma testi yaz; müşteri listesi hatasını alanın altında söyle (`JobFormPage` gibi); `QuoteFormPage` iki sorun için de kontrol edilir (taslak düzenleme sürümü ve müşteri listesi) — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; spec 0003 kodu, 0005'in kapsamı dışında
- **B-30** — Menü, bölümün alt sayfalarında bölümü seçili göstermiyor: `/isler/yeni` ve `/isler/:id/plan` sayfalarında "İşler ve Gelir", `/teklifler/yeni` sayfasında "Teklif Hattı" vurgulanmıyor; mockup S-3 ve S-5 vurguluyor — Source: spec 0005, VERIFY round 1, I-1 (web/src/components/Sidebar.tsx:51, `end`) — Severity: Info
  — Recommendation: `end` yalnız Karne (`/`) bağlantısında kalsın; alt sayfalarda `aria-current` doğrulayan bir `Sidebar` testi yaz — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; gezinme çalışıyor, yalnız görünüm
- **B-31** — Hedefler ekranı ile işler ekranları (liste, gelir planı paneli, planı düzenle) sunucuya ulaşılamadığında genel hata metnini gösterir; Karne ve Teklif Hattı "Sunucuya ulaşılamadı" der — Source: spec 0007, main (0011) birleştirmesi (web/src/pages/TargetsPage.tsx); spec 0005, main (0011) birleştirmesi (web/src/pages/JobsPage.tsx, web/src/components/JobPlanPanel.tsx, web/src/pages/PlanEditPage.tsx) — Severity: Info
  — Recommendation: destek kodu yokken aynı metni kullan; sonraki ekranları da (tahsilat, giderler, kullanıcılar) aynı anda kontrol et — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; hata yine görünüyor, yalnız metin genel
- **B-34** — Public uçlarda güvenlik olayı yazılmıyor: `docs/security.md` anomaliler için söz veriyor, ama geçersiz bağlantı denemesi (`link_invalid`) ve 429 hiçbir olay bırakmaz — Source: spec 0009, review round 1, L-3 (src/Scorecard.PublicQuotes/PublicQuotesModule.cs, docs/security.md) — Severity: Low
  — Recommendation: her istekte değil, IP başına pencerede bir kez `SecurityEvent` yaz (tür, IP, sayı; anahtar ve özeti yazılmaz), log seli oluşmadığını test et — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; 256 bit anahtar taramayla bulunamaz, IP sınırı çalışıyor
- **B-36** — `shownData` yalnız son hataya bakar: 403/404'ten sonra gelen 5xx, önbellekteki eski veriyi yeniden gösterir — Source: spec 0005, review round 3, I-1 (web/src/api/shownData.ts) — Severity: Info
  — Recommendation: `QueryCache.onError` 403/404'te o sorgunun verisini önbellekten silsin (App.tsx ve test istemcisi) — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; kullanıcı yalnız daha önce gördüğü veriyi görür, sunucu yazmayı reddeder
