# Spec 0001 — Walking skeleton: kiracıya bağlı giriş ve boş karne

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done

## Intent
Şirket Karnesi'nin ilk dilimi ürünün iskeletini uçtan uca ayağa kaldırır. Bir kurum kullanıcısı
e-posta ve parolasıyla giriş yapar ve kendi kurumunun karnesini görür. Karne henüz veri
olmadığı için boştur, ama gerçek kaynaktan, kuruma bağlı olarak gelir. Kullanıcı başka bir
kurumun verisine hiçbir yoldan ulaşamaz. Başarı, çalışan bir zincirdir: giriş → kuruma bağlı
oturum → karne ekranı. Aynı zamanda `scripts/check` gerçek build, lint ve test adımlarıyla
yeşil olur. Kapsam dışı: teklif, iş, gider ve hedef verisi; Google ve Microsoft ile giriş; kayıt
ekranı; giriş sertleştirmesi (spec 0002).

## Requirements
- R-1: Kurum ve kullanıcılar bu dilimde ekrandan oluşturulmaz. Geliştirme ortamında iki kurum
  hazır gelir: **Boreas Mühendislik A.Ş.** ve **Kuzey Enerji A.Ş.** Her kurumda dört rolün
  (sahip, satış, finans, görüntüleyici) her birinden bir kullanıcı vardır. Seed parolaları
  repoya girmez; geliştirme ortamının gitignore'daki `.env` dosyasından okunur, `.env.example`
  yalnız yer tutucu taşır.
- R-2: Kullanıcı e-posta ve parolayla giriş yapar. Giriş, kullanıcıyı bağlı olduğu tek kuruma
  bağlar. Bir e-posta yalnız bir kullanıcıya ve bir kuruma aittir. E-posta büyük/küçük harfe
  duyarsızdır: küçük harfe çevrilerek saklanır ve karşılaştırılır.
- R-3: Hatalı giriş, hangi bilginin yanlış olduğunu açığa vurmaz. Var olmayan e-posta ile yanlış
  parola aynı mesajı verir.
- R-4: Giriş yapmamış kullanıcı korunan bir adrese giderse giriş ekranına yönlenir. Girişten
  sonra gitmek istediği adrese döner.
- R-5: Oturum kullanıcı fark etmeden 14 güne kadar sürer. Kısa ömürlü erişim, arka planda
  yenilenir. Yenileme mümkün değilse (süre doldu ya da çıkış yapıldı) kullanıcı giriş ekranına
  "oturum süresi doldu" mesajıyla döner.
- R-6: Çıkış oturumu sonlandırır. Çıkıştan sonra korunan adresler yeniden giriş ister.
- R-7: Karne açılış ekranıdır ve dört kahraman sayıyı, son 6 ayın hedef/gerçekleşme alanını,
  geciken tahsilatları ve gider dağılımını gösterir (brief Akış D). Bu dilimde veri olmadığı
  için hepsi boş durumdadır; değerler kurumun kendi verisinden hesaplanır, sabit yazılmaz.
- R-8: Karnenin dönemi kurumun saat dilimine ve mali yıl başlangıcına göre bugünün çeyreği ve
  ayıdır. Seed kurumlarında mali yıl Ocak'ta başlar, saat dilimi `Europe/Istanbul`'dur.
- R-9: Dört rolün dördü de karneyi okur. Yan menü rol matrisine göre öğe gösterir
  (`docs/security.md`): Sahip altı öğeyi, Görüntüleyici yalnız Karne'yi görür. Karne dışındaki
  öğeler pasiftir ve "yakında" etiketi taşır.
- R-10: Rolün yetkisi olmayan bir bölümün adresine gidilirse "Bu sayfaya erişiminiz yok" sayfası
  görünür. Rolün yetkili olduğu ama henüz yapılmamış bir bölümün adresine gidilirse kullanıcı
  karneye yönlendirilir.
- R-11: Bir kurumun kullanıcısı başka bir kurumun karnesine ya da herhangi bir kaynağına
  ulaşamaz. Başka kurumun kimliğiyle yapılan istek "bulunamadı" sonucu verir, "yetkisiz" değil
  (varlık sızdırılmaz).
- R-12: Karne alınamazsa kullanıcı bir hata mesajı, destek için bir kod ve "Tekrar dene" düğmesi
  görür. Destek kodu isteğin tam iz kimliğidir (traceId); seçilip kopyalanabilir. Mockup'taki
  kısa kod görsel örnektir.
- R-13: Doğrulama sözleşmesi gerçek adımlarla çalışır: build, format, lint, birim, mimari,
  bileşen ve entegrasyon testleri ile bağımlılık güvenlik taraması. CI aynı sözleşmeyi koşar.

## User experience
- **Flow:** Kullanıcı uygulama adresine gelir → giriş ekranı (S-1) → e-posta ve parola girer →
  karne (S-4). Hatalı bilgi → S-2. Oturum süresi dolmuşsa → S-3. Karne yüklenirken S-5, alınamazsa
  S-6. Görüntüleyici yetkisi olmayan bir bölüme giderse S-7. Çıkış → S-1.
- **States:**
  - S-1 Giriş — varsayılan
  - S-2 Giriş — hatalı bilgi (genel mesaj, e-posta alanı korunur)
  - S-3 Giriş — oturum süresi doldu
  - S-4 Karne — boş (Sahip; dört kart ₺0 ve "—", grafik ve listelerde boş durum metni)
  - S-5 Karne — yükleniyor
  - S-6 Karne — hata (mesaj, destek kodu, Tekrar dene)
  - S-7 Yetkisiz sayfa (Görüntüleyici; menüde yalnız Karne)
  - S-8 Karne — boş, telefon (390 px)
- **Design reference:** Claude artifact "Şirket Karnesi — Spec 0001 mockup: giriş ve boş karne",
  sabit sürüm `1797758684-8074` (2026-12-20):
  https://claude.ai/artifact/5qexhXGCehg8VHfgect15R — artboard'lar S-1…S-8 adlarını taşır.
  Görsel dil brief v2.0 §5 mockuplarından alınmıştır. Tasarımın sonraki bir sürümü bu spec'i
  değiştirmez; değişiklik R-08 ile spec değişikliğidir.
- **Accessibility:** Giriş akışı yalnız klavyeyle tamamlanır (Tab sırası: e-posta → parola →
  Giriş yap). Her alanın görünür etiketi vardır. Hata ve oturum mesajları ekran okuyucuya
  duyurulur (alert). Metin kontrastı en az 4.5:1. Dokunma hedefleri en az 44 px. Pasif menü
  öğeleri erişilebilir olarak pasif bildirilir.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu
- Sensitive area: Kimlik ve yetki
- Split: proposed 0001 (iskelet + giriş + boş karne) and 0002 (giriş sertleştirme); accepted — human, 2026-12-20.
- **Production'a çıkılmaz:** 0001 yalnız geliştirme ortamında yaşar. Hesap kilidi, giriş hız
  sınırı ve yenileme token'ı yeniden kullanım tespiti 0002'de gelir; 0002 olmadan production
  yoktur. Seed verisi yalnız geliştirme ortamında yüklenir.
- Out of scope: kayıt ve kurum açma ekranı; parola sıfırlama; Google/Microsoft ile giriş (v1'de
  sonraki spec); teklif, iş, gider, hedef verisi ve ekranları; karne önbelleği; k6 yük paketi
  (karne verisi gelince); haftalık e-posta özeti; Excel içe aktarımı.
- Arayüz yalnız Türkçe.

## Acceptance criteria
- [ ] AC-1 — Seed'deki bir kullanıcı doğru e-posta ve parolayla giriş yapınca kendi kurumunun karnesine gelir; başlıkta adı ve rolü, menü altında kurum adı görünür. Korunan bir adrese girişsiz gidilirse önce giriş ekranı (S-1) gelir, girişten sonra o adrese dönülür.
- [ ] AC-2 — E-posta büyük/küçük harf farkıyla yazılsa da giriş başarılıdır. Var olmayan e-posta ve yanlış parola aynı genel mesajı verir ("E-posta veya parola hatalı"); e-posta alanı korunur, oturum açılmaz (S-2).
- [ ] AC-3 — Boş karne (S-4): hedef kartı "— → ₺0" (hedef girilmemiş), diğer üç kahraman sayı ₺0; grafik ve iki liste boş durum metniyle görünür; değerler kurumun verisinden hesaplanır. Dönem etiketi kurumun bugünkü çeyreğidir.
- [ ] AC-4 — Karne yüklenirken S-5 görünür. Karne alınamazsa S-6 (mesaj, isteğin tam traceId'si, Tekrar dene) görünür; Tekrar dene başarılı olunca karne gelir.
- [ ] AC-5 — Boreas kullanıcısı Kuzey Enerji'nin karnesine ya da herhangi bir kaynağına ulaşamaz: başka kurumun kimliğiyle yapılan her istek "bulunamadı" (404) döner, "yetkisiz" (403) değil. Bu, iç API'deki her uç için komşu kiracı testiyle kanıtlanır.
- [ ] AC-6 — Dört rolün her biri karneyi okur. Sahip menüde altı öğe görür, Karne dışındakiler pasif ve "yakında" etiketlidir. Görüntüleyici menüde yalnız Karne'yi görür ve yetkisi olmayan bir bölümün adresine gidince S-7 görünür. Yetkili rol henüz yapılmamış bir bölümün adresine gidince karneye yönlendirilir.
- [ ] AC-7 — Erişim süresi (15 dk) dolduktan sonraki ilk istek, giriş sormadan başarılı olur. Yenileme mümkün değilse kullanıcı S-3 mesajıyla giriş ekranına döner.
- [ ] AC-8 — Çıkış sonrası giriş ekranı (S-1) görünür; geri tuşu ya da karne adresi yeniden giriş ister; eski oturum yenilenemez.
- [ ] AC-9 — Giriş akışı yalnız klavyeyle tamamlanır, alanların etiketleri vardır, S-2/S-3 mesajları ekran okuyucuya duyurulur; 390 px genişlikte karne yatay kaydırma olmadan okunur (S-8).
- [ ] AC-10 — `./scripts/check` fast ve full profillerde gerçek adımlarla (build, format, lint, birim, mimari, bileşen, entegrasyon, bağımlılık taraması) yeşildir; her test adımı sıfırdan fazla test koşar; residue testi iki profilde temizdir; CI aynı sözleşmeyi koşar ve yeşildir.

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
