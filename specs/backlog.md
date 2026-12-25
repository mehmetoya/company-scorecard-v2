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
- **B-24** — Kurumda başka Sahip ya da Satış yoksa "Sorumluyu değiştir" penceresinde seçilecek kimse yoktur; Kaydet yine "Yeni sorumluyu seçin." der — Source: spec 0004, review round 1, I-1 (web/src/components/AssignQuoteDialog.tsx) — Severity: Info
  — Recommendation: liste boşsa "Devredilebilecek başka kullanıcı yok." metnini göster, Kaydet'i kapat — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; veri etkilenmiyor
- **B-25** — Kaydetme başarısız olunca (409) `disabled` olan Kaydet klavye odağını düşürür; pencere kapanıp açılınca eski sürüm kaldığı için sayfa yenilenene kadar yine 409 gelir. Sorumlu penceresinde görüldü, Sonuçlandır penceresi aynı kalıbı kullanıyor; işin tamamlama ve iptal onayında, kullanıcı davet formunda, rol ve kapatma pencerelerinde de odak `body`'ye düşüyor; pencere kapanırken onu açan düğme `disabled` olmuşsa odak hiçbir yerde kalmıyor — Source: spec 0004, VERIFY round 1, L-1 ve I-1 (web/src/components/AssignQuoteDialog.tsx, CloseQuoteDialog.tsx, web/src/pages/QuotePipelinePage.tsx); spec 0005, VERIFY round 1, L-3 (web/src/components/JobPlanPanel.tsx, ConfirmDialog.tsx); spec 0006, review round 2, I-2 (web/src/components/JobPlanPanel.tsx, `close`); spec 0010, VERIFY round 1, L-2 (web/src/pages/UsersPage.tsx, web/src/components/ChangeRoleDialog.tsx, CloseUserDialog.tsx) — Severity: Low
  — Recommendation: hatada odağı uyarıya ya da ilk alana ver; açan düğme `disabled` ise odağı panel başlığına ver; 409'da teklif (iş panelinde iş) sorgularını geçersiz kıl — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; mesaj sayfayı yenilemeyi söylüyor, kimse takılmıyor
- **B-26** — Karne serisinde ay adları büyük harf ve kalın ("TEMMUZ"), mockup'ta "Temmuz"; üst çubuktaki Çıkış düğmesi 36 px (hedef 44 px) — Source: spec 0007, VERIFY round 1, I-1 ve I-3 (web/src/pages/ScorecardPage.tsx, web/src/components/AppShell.tsx) — Severity: Info
  — Recommendation: ikisini tek görünüm düzeltmesinde topla — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; bu spec'ten önce de böyleydi
- **B-27** — Karne'nin hata başlığı ("Sunucuya ulaşılamadı") `div`; Teklif Hattı ve mockup `h2` kullanıyor, ekran okuyucu başlık listesinde görmez — Source: spec 0011, VERIFY round 1, I-4 (web/src/pages/ScorecardPage.tsx, `Failed`) — Severity: Info
  — Recommendation: başlığı `h2` yap — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; bu spec'ten önce de böyleydi
- **B-28** — Açık form, alanlarını açılışta kopyalar ama kaydederken sürümü canlı sorgudan alır: bağlantı dönünce sorgu yeniden okunursa eski alanlar yeni sürümle gider ve başkasının revizyonunu 409 almadan ezer (0005 M-1 kalıbı, spec 0003'ten beri). Ayrıca müşteri listesi yüklenemezse teklif formu boş liste gösterir — Source: spec 0005, review round 1, L-1 (web/src/pages/RevisionPage.tsx:32-36,64-65; web/src/pages/QuoteFormPage.tsx:136) — Severity: Low
  — Recommendation: sürümü alanlarla aynı kopyadan al (`const [quote] = useState(opened)`), `onlineManager` ile yeniden bağlanma testi yaz; müşteri listesi hatasını alanın altında söyle (`JobFormPage` gibi); `QuoteFormPage` iki sorun için de kontrol edilir (taslak düzenleme sürümü ve müşteri listesi) — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; spec 0003 kodu, 0005'in kapsamı dışında
- **B-29** — Giderler'deki ay süzgeci bugünün 24 ay gerisini ve ilerisini sunar, API ise 2000–2099 arasını kabul eder: daha eski ya da daha ileri tarihli tek seferlik gidere yalnız adresteki `?ay=` ile ulaşılır — Source: spec 0008, review round 1, I-2 (web/src/pages/ExpensesPage.tsx) — Severity: Info
  — Recommendation: süzgecin aralığını kurumun ilk ve son giderinin ayına göre genişlet ya da yıl seçimi ekle — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; kayıt sonrası sayfa giderin kendi ayını açar, tutarlar etkilenmiyor
- **B-31** — Hedefler ekranı, işler ekranları (liste, gelir planı paneli, planı düzenle) ve kullanıcılar ekranı sunucuya ulaşılamadığında genel hata metnini gösterir; Karne ve Teklif Hattı "Sunucuya ulaşılamadı" der — Source: spec 0007, main (0011) birleştirmesi (web/src/pages/TargetsPage.tsx); spec 0005, main (0011) birleştirmesi (web/src/pages/JobsPage.tsx, web/src/components/JobPlanPanel.tsx, web/src/pages/PlanEditPage.tsx); spec 0010, main (0005) birleştirmesi (web/src/pages/UsersPage.tsx) — Severity: Info
  — Recommendation: destek kodu yokken aynı metni kullan; sonraki ekranları da (tahsilat, giderler) aynı anda kontrol et — Deferred by: Mehmet Oya, 2026-12-25, kalıcı talimatla; hata yine görünüyor, yalnız metin genel
- **B-32** — Serbest metin alanındaki NUL (ya da başka denetim karakteri) 400 yerine 500 döndürüyor: gider açıklaması ve kategori adında görüldü; müşteri, teklif ve iş metinlerinde de beklenir, denenmedi — Source: spec 0008, VERIFY round 1, L-5 (src/Scorecard.Application/Expenses/ExpenseRules.cs, AddCategory.cs) — Severity: Low
  — Recommendation: denetim karakterini alan hatasıyla reddeden tek ortak doğrulama kuralı (0011'in e-posta kuralı gibi), bütün serbest metin alanlarında; satır sonu çok satırlı alanlarda geçerli kalır — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; kayıt yazılmıyor, yalnız hata kodu yanlış
- **B-33** — İç API'de hız sınırı yok (`docs/security.md` 300 istek/dk diyor): Sahip davet ucuyla e-postaların üründe kayıtlı olup olmadığını sınırsız deneyebilir; hiç kullanılmayan davet de e-postasını kalıcı olarak tutar, adres başka kurumda kullanılamaz — Source: spec 0010, review round 1, L-2 (src/Scorecard.Api/Endpoints/UserEndpoints.cs, src/Scorecard.Infrastructure/Identity/UserAccounts.cs) — Severity: Low
  — Recommendation: kullanıcı başına iç API sınırını ekle (429 + `Retry-After`); kullanılmamış daveti silip e-postayı boşaltan bir yol ver — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; yalnız Sahip rolü erişir, her davet EventLog'dadır
- **B-34** — Public uçlarda güvenlik olayı yazılmıyor: `docs/security.md` anomaliler için söz veriyor, ama geçersiz bağlantı denemesi (`link_invalid`) ve 429 hiçbir olay bırakmaz — Source: spec 0009, review round 1, L-3 (src/Scorecard.PublicQuotes/PublicQuotesModule.cs, docs/security.md) — Severity: Low
  — Recommendation: her istekte değil, IP başına pencerede bir kez `SecurityEvent` yaz (tür, IP, sayı; anahtar ve özeti yazılmaz), log seli oluşmadığını test et — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; 256 bit anahtar taramayla bulunamaz, IP sınırı çalışıyor
- **B-35** — Ekranda veri varken yeniden okuma başarısız olursa eski liste ve toplamlar hiçbir şey söylemeden kalır; kaydedilen bir tahsilattan sonra satır hâlâ gecikmiş görünebilir, ikinci tıklama 409 alır, yani hiçbir şey iki kez yazılmaz — Source: spec 0006, review round 2, L-2 (web/src/pages/JobsPage.tsx, CollectionsPage.tsx, QuotePipelinePage.tsx, web/src/components/JobPlanPanel.tsx; spec 0008 ile aynı kurala geçen ExpensesPage.tsx; spec 0010, UsersPage.tsx) — Severity: Low
  — Recommendation: ortak bir uyarı: "Liste yenilenemedi, eski olabilir" ve "Tekrar dene"; 0005'in 403/404 yardımcısının yanında durur — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; veri yanlış yazılmıyor, sunucu eski sürümü reddediyor
- **B-36** — `shownData` yalnız son hataya bakar: 403/404'ten sonra gelen 5xx, önbellekteki eski veriyi yeniden gösterir — Source: spec 0005, review round 3, I-1 (web/src/api/shownData.ts) — Severity: Info
  — Recommendation: `QueryCache.onError` 403/404'te o sorgunun verisini önbellekten silsin (App.tsx ve test istemcisi) — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; kullanıcı yalnız daha önce gördüğü veriyi görür, sunucu yazmayı reddeder
- **B-37** — Bağlantıyla parola kaydedilince giriş sayfası açılır ama işlemin başarılı olduğunu söyleyen bir şey görünmez — Source: spec 0010, VERIFY round 1, I-1 (web/src/pages/SetPasswordPage.tsx, LoginPage.tsx) — Severity: Info
  — Recommendation: giriş sayfasında durum satırı göster: "Parolanız kaydedildi, giriş yapın." — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; kişi yeni parolasıyla girebiliyor
- **B-39** — Çıkış ve yakalanan yenileme tekrarı yalnız o token ailesini iptal eder, kullanıcının damgasını değiştirmez: çalınmış oturumun access token'ı en fazla 15 dakika daha parola bağlantısı oluşturabilir — Source: spec 0010, review round 2, L-1 (src/Scorecard.Infrastructure/Identity/UserAccounts.cs, RefreshTokenStore.cs) — Severity: Low
  — Recommendation: yönetim yazmalarında token'ın ailesinin sürdüğünü de denetle ya da tekrar yakalanınca damgayı değiştir — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; pencere 15 dakika, her bağlantı EventLog'dadır
- **B-40** — 403 ya da 404 pencereyi ekrandan kaldırır ama açık durumu silmez: sonraki okuma başarılı olunca tahsilat penceresi bugünün tarihi ve satırın tam tutarıyla kendiliğinden açılır, yazılanlar gider — Source: spec 0006, review round 3 I-3 ve VERIFY round 1 L-3 (web/src/pages/CollectionsPage.tsx, web/src/components/JobPlanPanel.tsx; aynı kalıp web/src/pages/ExpensesPage.tsx silme penceresinde) — Severity: Low
  — Recommendation: gösterilecek veri kalmayınca pencere durumunu da sıfırla — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; geçici bir 403/404 ve ayrıca Kaydet gerekir, kayıt geri alınabilir
- **B-41** — 1024 px'te aylık tutar yaklaşık 12 milyon lirayı geçince projeksiyon tablosunun "Birikimli net" sütunu kutunun kenarında kesilir; kutu kaydırılınca görünür — Source: spec 0008, VERIFY round 1, I-1 (web/src/components/ProjectionPanel.tsx) — Severity: Info
  — Recommendation: dar ekranda hücre boşluğunu azalt — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; plan R-14 kutu içinde kaydırmayı seçti
- **B-42** — Public uçların pencere sayacında iki küçük boşluk var: (a) yeni sayaç `ends = MinValue` ile başlar, çatının temizliği onu ilk isteği sayılmadan silebilir ve o pencere sınırın iki katını geçirebilir; (b) pencere duvar saatiyle ölçülür, sunucu saati geri alınırsa açık pencereler uzar — Source: spec 0009, review round 2, L-1 ve I-1 (src/Scorecard.PublicQuotes/WindowLimiter.cs:13,23,35) — Severity: Low
  — Recommendation: `ends` değerini şimdiki zamanla başlat, süreyi `GetTimestamp`/`GetElapsedTime` ile ölç — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; aralık çok kısa, veritabanı yine tek onaya izin verir
- **B-44** — `ParallelRequests_NeverPassTheLimit` testi, `WindowLimiter` içindeki `lock (gate)` silinince de yeşil kalıyor; kilitsiz denemede Kestrel üzerinde 12 turun 10'u 20'lik sınırdan 21–23 istek geçirdi — Source: spec 0009, VERIFY round 2, L-1 (tests/Scorecard.Api.IntegrationTests/PublicQuoteLimitTests.cs:89, src/Scorecard.PublicQuotes/WindowLimiter.cs:33) — Severity: Low
  — Recommendation: `IPublicQuoteLimits.TakeRequest` HTTP olmadan doğrudan sınansın: 20 yeni bağlantı, sınırın 4 katı çağrı, 8 iş parçacığı; tam sınır kadarı geçmeli — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; Low bulgu tur sınırı doldu, ürün kodu doğru
- **B-45** — Hesabı kapanan, rolü değişen ya da teklifi devredilen satışçının bildiği müşteri bağlantısı çalışmaya devam eder: teklifi ve sonradan gönderilen revizyonu görebilir, uydurma bir adla onaylayabilir; teklif KAZANILDI olur, iş açılır ve silinemeyen kayda yanlış ad girer — Source: spec 0009, 0010 birleştirme incelemesi, L-1 (src/Scorecard.Infrastructure/Identity/UserAccounts.cs `Apply`, docs/domain.md:162) — Severity: Low
  — Recommendation: bağlantıyı kendiliğinden bitirme, çünkü müşterinin elindeki gerçek bağlantı da ölür; kapatma, rol değişikliği ve devirde Sahip'e o kişinin etkin müşteri bağlantılarını gösterip iptal seçeneği ver, kararı `docs/domain.md`'ye yaz — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; yazılı kurala aykırı değil, yalnız bildiği bağlantıyla ve en çok 21 gün sürer, IP kaydedilir, Sahip iptal edebilir
- **B-46** — TLS'i ters vekil sonlandırırsa uygulama isteği http sanır (`X-Forwarded-Proto` okunmuyor) ve `Strict-Transport-Security` başlığını yazmaz — Source: B-13 düzeltmesi, 2026-12-26 (src/Scorecard.Api/Program.cs `UseHsts`, src/Scorecard.Api/Http/ReverseProxy.cs) — Severity: Low
  — Recommendation: dağıtım seçilince HSTS'yi vekilde yaz ya da aynı güvenilir listeyle `XForwardedProto`'yu da aç — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; B-13'ün kapsamı yalnız istemci adresiydi, yenileme çerezi `Secure` kalıyor

## Kapananlar

<!-- Kapanan kayıt yukarıdan silinir, burada tek satır kalır: numara, tarih, ne yapıldığı. -->

- B-13 — kapandı, 2026-12-26: istemci adresi yalnız `ReverseProxy:TrustedProxies` listesindeki vekilden okunur; IPv6 /64 ağıyla sayılır.
- B-43 — kapandı, 2026-12-26: önbellek ve istekler oturumun sahibine bağlandı; başka kullanıcının oturumu gelince ekran boşalır, bekleyen istek yeni adla gönderilmez.
