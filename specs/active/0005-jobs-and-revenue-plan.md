# Spec 0005 — İş ve gelir planı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done

## Intent
Kazanılan teklif bugün hiçbir şeye dönüşmüyor; hangi ay ne kadar para bekleneceği Excel'de tutuluyor.
Bu spec kazanılan tekliften ya da doğrudan iş açar ve sözleşme tutarını aylara dağıtır. Başarı: her
işin planı sözleşme tutarına kuruşu kuruşuna eşittir ve hiçbir ekranda ikinci kez girilmez. Kapsam
dışı: tahsilat işaretleme (0006), projeksiyon (0008).

## Requirements
- R-1: İş `İŞ-NNN` numarası alır; sıra her kurumda 001'den başlar, yıla göre sıfırlanmaz, numara bir
  daha verilmez (BR-11). İş durumları AKTİF → TAMAMLANDI | İPTAL; kapalı iş yeniden açılmaz (BR-4).
- R-2: Teklif KAZANILDI ile kapanınca aynı işlemde bir iş ve gelir planı açılır: müşteri ve başlık
  teklifin, sözleşme tutarı son revizyonun tutarıdır. İş açılamazsa teklif de kapanmaz. Kullanıcı
  dağıtım seçmezse plan tek seferlik ve içinde bulunulan aydır. Bir tekliften en çok bir iş açılır.
- R-3: Sahip, işi olmayan kazanılmış tekliften ya da teklifsiz (müşteri, başlık, tutar) iş açabilir.
- R-4: Dağıtım şablonları (BR-12): tek seferlik (bir ay) · eşit taksit (2–60, ardışık aylar) · aylık
  bitişli (ilk ve son ay, en çok 60 ay; tutar aylara bölünür) · aylık süresiz (tutar her ayın tutarıdır).
  Bölmede her satır kuruşa aşağı yuvarlanır, kalan son satıra eklenir.
- R-5: Süresiz işte plan her zaman içinde bulunulan aydan 12 ay ilerisine kadar satır içerir (BR-15);
  ay döndükçe eksik satırlar kendiliğinden eklenir. Sahip süresiz işi bir son ay seçerek bitirir;
  sonraki bekleyen satırlar plandan çıkar.
- R-6: Sahip AKTİF işin bekleyen satırlarını elle düzenler (ay ve tutar; satır ekler, çıkarır). Süresiz
  iş dışında toplam sözleşme tutarına eşit değilse kaydedilmez ve fark gösterilir. Tahsil edilmiş satır değişmez.
- R-7: İPTAL edilen işin bekleyen satırları gösterilir ama hiçbir toplama girmez. TAMAMLANDI yalnız
  bekleyen satır kalmadığında seçilir.
- R-8: Yetki: Sahip tümü; Satış ve Finans bütün işleri okur; Görüntüleyici görmez. Kazanma ile iş
  açılışı teklifi kapatan Satış'ın yetkisiyle olur. Başka kurumun işi "bulunamadı" ile yanıtlanır.
- R-9: Açılış, plan düzenleme, bitirme, tamamlama ve iptal EventLog'a önceki/yeni değer ve kişiyle
  yazılır (BR-10). Kullanıcı ekranı açtıktan sonra iş değiştiyse değişiklik "İş bu arada değişti;
  sayfayı yenileyip tekrar deneyin." ile reddedilir.

## User experience
- **Flow:** Sonuçlandır → Kazanıldı → dağıtım seç (varsayılan hazır) → iş açıldı bilgisi ve bağlantısı.
  Menü İşler → liste → iş seç → gelir planı → Planı düzenle. İşler → Yeni iş → form → liste.
- **States:** S-1 liste ve seçili işin planı · S-2 iş yok · S-3 yeni iş formu, doğrulama hatası ·
  S-4 sonuçlandır penceresinde dağıtım seçimi · S-5 planı düzenle, toplam tutmuyor (fark) · S-6 salt
  okunur (Satış, Finans) · S-7 yüklenemedi (mesaj, destek kodu, Tekrar dene)
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Para, Kiracı izolasyonu
- Out of scope: tahsilat, projeksiyon, sözleşme tutarını sonradan değiştirme, işi yeniden açma, iş silme.

## Acceptance criteria
- [ ] AC-1 — Kurumun ilk işi `İŞ-001`, sonraki `İŞ-002` olur; aynı anda açılan işler farklı numara alır;
  başka kurum sırayı etkilemez; yıl değişince sıra sıfırlanmaz.
- [ ] AC-2 — 720.000'lik son revizyonlu teklif Kazanıldı ile kapanınca tek işlemde 720.000'lik iş ve
  içinde bulunulan ayda tek satır açılır; dağıtım seçilirse ona göre açılır (S-4); iş kaydı başarısızsa
  teklif açık kalır; aynı teklife ikinci iş açılamaz, paralel denemede biri kazanır.
- [ ] AC-3 — 100.000 üç taksitte 33.333,33 + 33.333,33 + 33.333,34 olur; her şablonda satır toplamı
  sözleşme tutarına eşittir; taksit 1 ve 61, son ayı ilk aydan önce olan plan reddedilir; 2 ve 60 kabul edilir.
- [ ] AC-4 — Süresiz işte 12 ay ilerisine kadar satır vardır; ay dönünce tek yeni satır eklenir, iki
  paralel okuma çift satır üretmez; iş bitirilince son aydan sonraki bekleyen satırlar kalkar, tahsil edilenler kalır.
- [ ] AC-5 — Plan düzenlemede toplam 0,01 eksik ya da fazla ise kaydedilmez ve fark görünür (S-5), eşitse
  kaydedilir; 0 ya da negatif satır reddedilir.
- [ ] AC-6 — Bekleyen satırı olan iş TAMAMLANDI yapılamaz; İPTAL edilir; kapalı iş değiştirilemez.
- [ ] AC-7 — Sahip iş açar ve düzenler; Satış ve Finans listeyi görür, düğme görmez (S-6), yazma isteği
  yetkisizdir; Görüntüleyici için okuma da yetkisizdir; Satış'ın kazandırdığı teklif iş açar.
- [ ] AC-8 — Başka kurumun işine, müşterisine ya da teklifine dayalı her istek "bulunamadı" alır ve o
  kurumun verisi değişmez.
- [ ] AC-9 — R-9'daki her olay EventLog'dadır; eski sürümle ya da paralel gelen değişiklikten yalnız biri kaydolur.
- [ ] AC-10 — S-1…S-7 durumları görünür; tutarlar kuruşluysa kuruşuyla okunur.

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
