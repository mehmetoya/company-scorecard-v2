# Spec 0002 — Giriş güvenliği: oturum zinciri, hesap kilidi, hız sınırı, güvenilir çıkış

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done

## Intent
Şirket Karnesi production'a çıkmadan önce girişin saldırılara dayanıklı olması gerekiyor; spec 0001
bunu açıkça bu spec'e bıraktı ("0002 olmadan production yoktur"). Bugün çalınan bir yenileme
anahtarı 14 gün geçerli kalıyor, parola sınırsız denenebiliyor ve başarısız bir çıkış oturumu
sessizce açık bırakıyor. Başarı: çalınan bir oturum anahtarı bir kez kullanıldığında o oturum
zincirinin tamamı kapanır; kaba kuvvet denemesi hesap kilidine ve hız sınırına takılır; kullanıcı
çıkış yaptığını sanıyorsa bu cihazda oturum gerçekten kapanmıştır. Kapsam dışı: parola sıfırlama,
Google/Microsoft ile giriş, iki adımlı doğrulama, yeni rol veya veri.

## Requirements
- R-1: Oturum her arka plan yenilemesinde yeni bir anahtar alır; kullanılan anahtar bir daha
  oturum açmaz (backlog B-8).
- R-2: Bir oturum zincirinin daha önce kullanılmış bir anahtarı yeniden gelirse bu, anahtarın
  çalındığı anlamına gelir: o zincirin tüm anahtarları geçersiz olur ve zincirdeki kullanıcı
  giriş ekranına "oturum süresi doldu" mesajıyla döner (0001 S-3 mesajı). Kullanıcının başka
  cihazlardaki (başka girişlerle açılmış) oturumları açık kalır.
- R-3: Aynı tarayıcıda birden fazla sekme aynı anda yenileme yaparsa kullanıcı çıkışa düşmez:
  yenilemeden sonraki 30 saniye içinde aynı eski anahtar yeniden gelirse yeniden kullanım
  sayılmaz ve aynı yeni oturumla sürdürülür. 30 saniyeden sonra gelirse R-2 uygulanır.
- R-4: Oturum zincirinin ömrü ilk girişten itibaren en çok 14 gündür; yenileme bu süreyi
  uzatmaz. Süre dolunca kullanıcı yeniden giriş yapar (0001 S-3).
- R-5: Bir hesapta art arda 5 hatalı parola denemesinden sonra hesap 15 dakika kilitlenir.
  Kilitliyken doğru parola da girişi açmaz; kilit sırasındaki denemeler süreyi uzatmaz (15 dakika
  ilk kilitten sayılır). Sayaç e-postaya göre tutulur. Başarılı bir giriş sayacı sıfırlar. Kilit mesajı
  ("Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin.") var olmayan bir e-posta için de
  aynı koşulda ve aynı biçimde görünür; mesaj ve süre hesabın var olup olmadığını açığa vurmaz
  (0001 R-3).
- R-6: Giriş denemeleri IP başına dakikada 10 ile sınırlıdır; yenileme ve çıkış bu sayıma girmez. Sınır aşılınca kullanıcı "Çok
  fazla istek. Biraz bekleyip tekrar deneyin." mesajını ve kalan bekleme süresini görür; Giriş
  yap düğmesi bu süre boyunca pasiftir, süre bitince kendiliğinden etkin olur. Kilit ve hız
  sınırı eşikleri yapılandırmadan okunur (backlog B-7 kalibrasyonu).
- R-7: Çıkış sunucuya iletilemezse (ağ hatası, sunucu hatası) kullanıcı yine giriş ekranına
  alınır, bu cihazdaki oturum kapanır ve "Çıkış sunucuya iletilemedi; bu cihazda oturum
  kapatıldı. Başka cihazlardaki oturumlarınız açık kalabilir." uyarısını görür. Sayfa
  yenilendiğinde oturum kendiliğinden geri gelmez; kullanıcı yeniden giriş yapana kadar giriş
  ekranında kalır (backlog B-9).
- R-8: Hesap kilidi, kilidin açılması ve yeniden kullanım tespiti güvenlik olayı olarak
  uygulama log'una ve izleme sistemine kaydedilir: zaman, kurum, kullanıcı (varsa) ve olay
  türü; ekranda gösterilmez. Kayıtta parola, anahtar ya da tam
  e-posta bulunmaz (`docs/security.md`).

## User experience
- **Flow:** Giriş ekranında art arda hatalı parola → 6. denemede S-1 (kilitli). Çok sayıda
  hızlı deneme → S-2 (bekleme süresi, düğme pasif) → süre bitince düğme etkin. Oturumu çalınan
  kullanıcı bir sonraki yenilemede S-3'e (0001 S-3 mesajı) düşer. Çıkış sunucuya iletilemezse →
  S-4; sayfa yenilense de S-4/S-1'de kalır. Telefon genişliğinde kilit durumu S-5.
- **States:**
  - S-1 Giriş — hesap kilitli (genel kilit mesajı, e-posta alanı korunur)
  - S-2 Giriş — çok fazla istek (mesaj, kalan süre, Giriş yap pasif ve süreyi gösterir)
  - S-3 Giriş — oturum sonlandırıldı (yeniden kullanım ya da 14 gün; 0001 S-3 ile aynı mesaj)
  - S-4 Giriş — çıkış sunucuya iletilemedi (uyarı, boş alanlar)
  - S-5 Giriş — hesap kilitli, telefon (390 px)
- **Design reference:** Claude artifact "Şirket Karnesi — Spec 0002 mockup: giriş güvenliği",
  sabit sürüm `1797766322-8c7e` (2026-12-20):
  https://claude.ai/artifact/BYGfTJ9jAd2xbnjyv6bRbV — artboard'lar S-1…S-5 adlarını taşır.
  Görsel dil spec 0001 mockup'ından (`1797758684-8074`) alınmıştır. Tasarımın sonraki bir
  sürümü bu spec'i değiştirmez; değişiklik R-08 ile spec değişikliğidir.
- **Accessibility:** S-1, S-2 ve S-3 mesajları ekran okuyucuya hemen duyurulur (alert); S-4
  uyarısı nazikçe duyurulur (status). S-2'deki kalan süre her saniye duyurulmaz: mesaj bir kez
  duyurulur, düğme etkin olduğunda bu da bir kez duyurulur. Pasif düğme klavyeyle odaklanabilir
  kalır ve neden pasif olduğu ona bağlı metinle okunur. Metin kontrastı en az 4.5:1, dokunma
  hedefleri en az 44 px; 390 px'te yatay kaydırma yoktur.

## Constraints & out of scope
- Sensitive area: Kimlik ve yetki
- Bu spec production'a çıkışın ön koşuludur (spec 0001, Constraints).
- Eşikler (5 deneme, 15 dk, dakikada 10, 30 sn, 14 gün) yapılandırmadan okunur; değerler
  `docs/security.md` başlangıç değerleridir, pilotta kalibre edilir (B-7).
- Out of scope: parola sıfırlama; iki adımlı doğrulama; CAPTCHA; yöneticinin kilidi elle açması;
  "tüm cihazlardan çık"; aktif oturum listesi; iç API ve public uçların hız sınırları (ilgili
  spec'lerle gelir); kilit ya da yeniden kullanım için kullanıcıya e-posta bildirimi; Google ve
  Microsoft ile giriş.
- Split: değerlendirildi; beş davranış tek yetenektir ("girişi production'a hazırla"), 10 kriter
  — tek spec olarak önerilir.

## Acceptance criteria
- [ ] AC-1 — Başarılı bir yenileme yeni bir oturum anahtarı verir; yenilemeden 30 saniye sonra
  eski anahtar oturum açmaz (oturum süresi doldu yanıtı).
- [ ] AC-2 — Kullanılmış bir anahtar 30 saniyeden sonra yeniden gelirse aynı zincirin en yeni
  anahtarı da geçersiz olur ve o zincirdeki tarayıcı bir sonraki istekte S-3'e düşer; aynı
  kullanıcının başka bir girişle açılmış oturumu çalışmaya devam eder. Başka bir kurumun
  kullanıcısının oturumu etkilenmez.
- [ ] AC-3 — Aynı eski anahtarla 30 saniye içinde gelen ikinci yenileme başarılı olur ve
  zincir iptal edilmez (iki sekme); 29. saniyede kabul, 31. saniyede yeniden kullanım sayılır.
- [ ] AC-4 — Girişten 14 gün sonra, arada kaç kez yenilenmiş olursa olsun, yenileme reddedilir
  ve kullanıcı S-3'e düşer.
- [ ] AC-5 — Art arda 5 hatalı parolanın ardından 6. deneme, doğru parola ile bile, S-1 mesajını
  verir; 15 dakika sonra doğru parola girişi açar. 4 hatalı denemeden sonra başarılı giriş sayacı
  sıfırlar (ardından 5 hatalı deneme daha gerekir). Var olmayan bir e-posta için 6. deneme aynı
  mesajı ve aynı yanıtı verir.
- [ ] AC-6 — Aynı IP'den bir dakika içinde 11. giriş denemesi S-2'yi gösterir: mesaj, kalan
  süre, pasif Giriş yap; süre bitince düğme kendiliğinden etkin olur ve deneme yapılabilir. Hız
  sınırı yanıtı hesabın var olup olmadığına göre değişmez.
- [ ] AC-7 — Çıkış isteği başarısız olursa (ağ hatası ya da sunucu hatası) kullanıcı S-4'ü
  görür; sayfa yenilendiğinde karne açılmaz ve giriş ekranı gelir. Başarılı çıkış davranışı 0001
  AC-8 ile aynı kalır.
- [ ] AC-8 — Hesap kilidi ve yeniden kullanım tespiti, zaman, kurum ve olay türüyle güvenlik
  olayı olarak kaydedilir; kayıtta parola, anahtar ve tam e-posta yoktur.
- [ ] AC-9 — S-1, S-2, S-3 mesajları alert, S-4 status olarak duyurulur; S-2'de kalan süre her
  saniye duyurulmaz; pasif düğme odaklanabilir ve nedeni okunur; S-5'te 390 px'te yatay
  kaydırma yoktur, dokunma hedefleri en az 44 px.
- [ ] AC-10 — Kilit ve hız sınırı eşikleri yapılandırmadan okunur: test ortamında farklı bir
  değer verildiğinde davranış o değere uyar.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
