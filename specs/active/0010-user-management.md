# Spec 0010 — Kullanıcı yönetimi: davet, rol, parola sıfırlama

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Self-critique: done

## Intent
Pilot şirket kendi kullanıcılarını bizim müdahalemiz olmadan yönetebilsin: Sahip ekibini davet eder, rol verir, ayrılanı
kapatır, parolasını unutana sıfırlama bağlantısı verir. Kapsam dışı: Google/Microsoft ile giriş (istemci
kimliği ve anahtarı gerekir), e-posta gönderimi (sağlayıcı seçilmedi).

## Requirements
- R-1: Ayarlar'da yalnız Sahip kurumun kullanıcılarını ad, e-posta, rol ve durumla (Etkin, Davet bekliyor, Kapalı) görür.
- R-2: Sahip ad, e-posta ve rolle davet eder; tek kullanımlık, 7 gün geçerli bağlantı bir kez gösterilir, Sahip kendisi iletir. Yeniden
  davet eski bağlantıyı geçersiz kılar. E-posta ürün genelinde tektir; kullanılamayan e-posta "Bu e-posta kullanılamıyor." alır.
- R-3: Davetli bağlantıdan parolasını (en az 10 karakter) belirler, hesabı etkinleşir ve giriş sayfasına yönlenir.
- R-4: Sahip rolü değiştirir ve kullanıcıyı kapatır ya da yeniden açar. Kurumda en az bir etkin Sahip kalır; son Sahip
  kendini ya da başkası onu düşüremez, kapatamaz.
- R-5: Sahip parola sıfırlama bağlantısı üretir (tek kullanımlık, 24 saat, bir kez gösterilir). Parola değişince kullanıcının bütün oturumları biter ve hesap kilidi kalkar.
- R-6: Rol değişimi, kapatma ve parola değişimi yenileme anahtarlarını iptal eder; açık erişim anahtarı en geç 15 dakikada
  düşer. Kapalı ya da davet bekleyen kullanıcı, doğru parolayla bile, yanlış parolayla aynı yanıtı alır.
- R-7: Bilinmeyen, dolmuş ve kullanılmış bağlantı aynı yanıtı alır; bağlantı anahtarının yalnız özeti saklanır, loglara yazılmaz. Bu uçlar giriş
  ucuyla aynı IP sınırındadır.
- R-8: Davet, etkinleşme, rol değişimi, kapatma, açma ve sıfırlama EventLog'a kim, kime, eski/yeni değerle yazılır; bağlantı yazılmaz.

## User experience
- **Flow:** Ayarlar → Kullanıcılar → Davet et → bağlantıyı kopyala → davetli parola belirler → giriş. Kullanıcı satırı →
  Rolü değiştir / Kapat / Parola sıfırlama bağlantısı.
- **States:** S-1 kullanıcı listesi · S-2 davet formu ve hata · S-3 bağlantı bir kez gösterilir · S-4 parola belirleme
  sayfası (davet ve sıfırlama) · S-5 bağlantı geçersiz · S-6 kapatma onayı · S-7 son Sahip engeli
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Kimlik ve yetki, Kiracı izolasyonu
- Out of scope: Google/Microsoft ile giriş, e-posta gönderimi, kendi kendine parola sıfırlama, iki aşamalı giriş, kullanıcı
  silme, çok kurumlu kullanıcı.

## Acceptance criteria
- [ ] AC-1 — Sahip kurumunun kullanıcılarını görür, başka kurumunkini görmez; diğer üç rol Ayarlar'ı görmez, istekleri yetkisizdir (S-1).
- [ ] AC-2 — Davetli bağlantıyla parola belirleyip davet edilen rolle girer; bağlantı ikinci kez, 7 gün dolunca ve yeniden davetten
  sonra çalışmaz; 9 karakter parola reddedilir, 10 kabul edilir (S-2…S-5).
- [ ] AC-3 — Kullanılan e-posta, başka kurumda olsa da, aynı mesajla reddedilir; büyük/küçük harf farkı aynı e-postadır.
- [ ] AC-4 — Rol değişince eski oturum yenilenemez ve yeni girişte yeni rol geçerlidir; son etkin Sahip düşürülemez ve
  kapatılamaz, iki Sahip aynı anda birbirini düşürürse biri kalır (S-7).
- [ ] AC-5 — Kapatılan kullanıcı doğru parolayla giremez, yanıtı yanlış parolayla aynıdır, oturumu yenilenemez; açılınca girer (S-6).
- [ ] AC-6 — Sıfırlama bağlantısı tek kez ve 24 saat çalışır; eski parola ve eski oturumlar geçersizdir; kilitli hesap girebilir.
- [ ] AC-7 — Başka kurumun kullanıcısına her istek "bulunamadı" alır ve kullanıcı değişmez.
- [ ] AC-8 — R-8 olayları EventLog'dadır; bağlantı anahtarı log, EventLog ve veritabanında açık yoktur; bilinmeyen/dolmuş/kullanılmış
  yanıtları aynıdır; IP sınırı aşılınca 429 döner.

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
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
