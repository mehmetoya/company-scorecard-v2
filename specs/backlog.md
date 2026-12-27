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
  — Recommendation: v1 nakit esasıyla sabit; pilot geri bildirimiyle karar ver — Deferred by: human, 2026-12-20, pilot verisi yok — Karar notu: `specs/kararlar.md`
- **B-2** — Ay kapanışı kilidi: geçmiş ay kilitlensin mi? v1 serbest + EventLog (BR-14) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: pilotun 4 haftasından sonra düzeltme sıklığına bakarak karar ver — Deferred by: human, 2026-12-20, pilot belirleyecek — Karar notu: `specs/kararlar.md`
- **B-3** — Ek hedef metrikleri (yeni iş sayısı, marj, tahsilat oranı) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1 yalnız tahsil edilen gelir; v2 planlamasında ele al — Deferred by: human, 2026-12-20, v1 kapsamı dışı — Karar notu: `specs/kararlar.md`
- **B-4** — KDV dahil/brüt gösterim tercihi kurum parametresi olsun mu? — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1 KDV hariç sabit (BR-9) — Deferred by: human, 2026-12-20, pilot talebi yoksa gerek yok — Karar notu: `specs/kararlar.md`
- **B-5** — Fiyatlama modeli (kurum başı sabit mi, kullanıcı başı mı) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: satış kararı; koda etkisi yok — Deferred by: human, 2026-12-20, ürün dışı karar — Karar notu: `specs/kararlar.md`
- **B-6** — Public onayın hukuki değeri: sözleşme şartlarına bağlanması için hukuk görüşü — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: v1'de BR-16 metni; pilot öncesi hukuk görüşü al — Deferred by: human, 2026-12-20, hukuk + satış kararı — Karar notu: `specs/kararlar.md`
- **B-7** — Rate limit eşikleri ve token ömrünün kalibrasyonu (`docs/security.md` başlangıç değerleri) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: pilotta 429 oranını izle, meşru müşteri kesiliyorsa gevşet — Deferred by: human, 2026-12-20, pilot verisi gerekli — Karar notu: `specs/kararlar.md`
- **B-46** — TLS'i ters vekil sonlandırırsa uygulama isteği http sanır (`X-Forwarded-Proto` okunmuyor) ve `Strict-Transport-Security` başlığını yazmaz — Source: B-13 düzeltmesi, 2026-12-26 (src/Scorecard.Api/Program.cs `UseHsts`, src/Scorecard.Api/Http/ReverseProxy.cs) — Severity: Low
  — Recommendation: dağıtım seçilince HSTS'yi vekilde yaz ya da aynı güvenilir listeyle `XForwardedProto`'yu da aç — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; B-13'ün kapsamı yalnız istemci adresiydi, yenileme çerezi `Secure` kalıyor
- **B-47** — Giriş ve parola belirleme sayfalarında kaydetme sürerken düğme `disabled` olur; istek başarısız olursa klavye odağı `body`'ye düşer (pencerelerdeki hali B-25 ile, tam sayfa formlardaki hali spec 0013 ile kapandı) — Source: B-25 düzeltmesi, 2026-12-26 (web/src/pages/SetPasswordPage.tsx, LoginPage.tsx; web/src/components/CollectDialog.tsx odağı kendisi geri verir) — Severity: Low
  — Recommendation: B-25 ile aynı: `aria-disabled` ve gönderimin başında `if (busy) return`; iki sayfa "Kimlik ve yetki" hassas alanındadır — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla (kapsam dışı bulgu); B-25 yalnız pencereleri ve davet formunu kapsıyordu, formda yazılanlar kaybolmuyor
- **B-48** — Giriş sayfasındaki "Parolanız kaydedildi" iletisini ekran okuyucu duyurmayabilir (bölge metniyle birlikte eklenir); ileti F5'ten sonra ve ikinci giriş denemesinde yeniden görünür — Source: backlog düzeltmelerinin 2. incelemesi, 2026-12-26 (web/src/pages/LoginPage.tsx `passwordSaved`) — Severity: Info
  — Recommendation: durum bölgesi baştan dursun, metin sonra yazılsın; ilk gönderimden sonra gizlensin — Deferred by: Mehmet Oya, 2026-12-26, kalıcı talimatla; inceleme de ertelemeyi önerdi, ileti ekranda görünüyor
- **B-54** — Önbellekli karnenin p95 < 800 ms hedefi (brief §10) ölçülmüyor, çünkü karne önbelleği yok; yük testi karneyi önbelleksiz, 2 saniye hedefiyle ölçer — Source: spec 0017, Constraints (docs/testing.md, k6) — Severity: Info
  — Recommendation: karne önbelleğini getiren spec, 800 ms eşiğini `tests/Scorecard.Api.IntegrationTests/Load/LoadReport.cs` içine ekler — Deferred by: Mehmet Oya, 2026-12-27, spec 0017 onayıyla

## Kapananlar

<!-- Kapanan kayıt yukarıdan silinir, burada tek satır kalır: numara, tarih, ne yapıldığı. -->

- B-13 — kapandı, 2026-12-26: istemci adresi yalnız `ReverseProxy:TrustedProxies` listesindeki vekilden okunur; IPv6 /64 ağıyla sayılır.
- B-43 — kapandı, 2026-12-26: önbellek ve istekler oturumun sahibine bağlandı; başka kullanıcının oturumu gelince ekran boşalır, bekleyen istek yeni adla gönderilmez.
- B-28 — kapandı, 2026-12-26: teklif ve revizyon formu sürümü alanlarla aynı kopyadan gönderir, taze okumayla açılır; müşteri listesi hatası alanın altında yazar.
- B-45 — kapandı, 2026-12-26: bağlantı kendiliğinden bitmez (karar docs/domain.md'de); Sahip, kullanıcı panelinde o kişinin etkin müşteri bağlantılarını görüp tek tek iptal eder, kapatma, rol ve devir pencereleri uyarır.
- B-42 — kapandı, 2026-12-26: pencere geçen süreyle ölçülür (saat düzeltmesi etkilemez); yeni sayaç boşta görünmez, temizlik onu ilk isteğinden önce silmez.
- B-44 — kapandı, 2026-12-26: sayaç HTTP olmadan 8 iş parçacığıyla sınanıyor; kilit silinince test 3 koşunun 3'ünde kırıldı, kilit yerinde (ürün kodu değişmedi).
- B-33 — kapandı, 2026-12-26: iç API kullanıcı başına 300 istek/dk ile sınırlı (429 + Retry-After); Sahip bekleyen daveti iptal eder, hiç giriş açmamış kullanıcı silinir ve e-posta boşalır.
- B-34 — kapandı, 2026-12-26: geçersiz bağlantı ve sınır aşımı SecurityEvent yazar; tür ve adres başına pencerede bir kez, sayısıyla; en çok 1.000 adres izlenir.
- B-39 — kapandı, 2026-12-26: access token oturum zincirini (fam) taşır; kullanıcı yönetimi her yazmada zincirin sürdüğünü denetler, çıkıştan ya da yakalanan tekrardan sonra 401 verir.
- B-40 — kapandı, 2026-12-26: veri 403/404 ile kalkınca tahsilat, iş planı, gider ve teklif pencerelerinin durumu da sıfırlanır; sonraki okuma pencereyi açmaz.
- B-36 — kapandı, 2026-12-26: 403/404 gelince sorgunun verisi önbellekten de silinir; sonraki 5xx eski veriyi geri getirmez.
- B-35 — kapandı, 2026-12-26: başarısız yeniden okumadan sonra liste ve ayrıntı ekranları "yenilenemedi, gördükleriniz eski olabilir" uyarısını ve "Tekrar dene" düğmesini gösterir (web/src/components/StaleNotice.tsx)
- B-31 — kapandı, 2026-12-26: liste ekranları tek ortak hata panelini kullanır (web/src/components/LoadFailed.tsx): destek kodu yoksa "Sunucuya ulaşılamadı"; müşteri listesi, projeksiyon, teklif ve gelir planı panelleri, teklif, revizyon, plan ve gider formu da bunu söyler; "Teklif bulunamadı" yalnız sunucunun cevabıdır
- B-25 — kapandı, 2026-12-26: kayıt sürerken düğme `disabled` yerine `aria-disabled` olur, odak düşmez ve ikinci basış istek göndermez; 409 ve 404 sonrası teklif yeniden okunur; açan düğme yoksa ya da kapalıysa, yeniden okuma odaktaki düğmeyi kaldırırsa odak panel başlığına gider (web/src/components/useKeptFocus.ts)
- B-32 — kapandı, 2026-12-26: bütün serbest metin alanları ve teklif/iş araması tek ortak kuralı kullanır (src/Scorecard.Application/Common/TypedText.cs): denetim karakteri 400 ve alan hatasıdır, çok satırlı alanlarda satır sonu ve sekme kalır; aramaya yapıştırılan sekme boşluk sayılır
- B-24 — kapandı, 2026-12-26: devredilecek kimse yoksa pencere "Devredilebilecek başka kullanıcı yok." der ve Kaydet kapalıdır
- B-26 — kapandı, 2026-12-26: Karne serisinde ay adları "Temmuz" biçiminde ve normal kalınlıkta; üst çubuktaki Çıkış düğmesi her genişlikte 44 px
- B-27 — kapandı, 2026-12-26: Karne'nin hata başlığı `h2`
- B-41 — kapandı, 2026-12-26: 768–1100 px arasında projeksiyon tablosunun iç hücre boşluğu 8 px; 1024 px'te aylık 99.999.999 ₺ ile de bütün sütunlar kutuya sığar (Chromium ölçümü), daha geniş tutar kutuda kayar
- B-29 — kapandı, 2026-12-26: ay süzgeci kurumun ilk ve son giderinin ayına kadar uzar; aralığı gider listesi yanıtı verir (`firstMonth`, `lastMonth`)
- B-37 — kapandı, 2026-12-26: bağlantıyla parola kaydedilince giriş sayfası "Parolanız kaydedildi, giriş yapın." der
- B-49 — kapandı, 2026-12-26: Satış'ın satırı kendi e-postasıyla aranır; başkasının satırı aktarılmış olsa da aynı "yalnız kendi teklifiniz" yanıtını alır, boş sorumlu her rolde yükleyenin kendisidir.
- B-50 — kapandı, 2026-12-26: sayı biçimi başka bir para birimi gösteren tutar hücresi, para birimini söyleyen bir hatadır; tırnak içinde elle yazılmış, listede olmayan adlar (`"HUF"`) tanınmaz.
- B-51 — kapandı, 2026-12-26: 4.000 karakteri aşan hücre alan kurallarından önce reddedilir, paylaşılan metin bir kez incelenir; aynı dosya 530 ms'den 80 ms'ye indi.
