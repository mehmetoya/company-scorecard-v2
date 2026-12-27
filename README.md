<div align="center">

# 📊 Şirket Karnesi

**KOBİ'ler için çok kiracılı yönetim karnesi: “Hedefin neresindeyiz?” sorusuna Excel'siz cevap.**

[![check](https://github.com/mehmetoya/company-scorecard-v2/actions/workflows/check.yml/badge.svg?branch=main)](https://github.com/mehmetoya/company-scorecard-v2/actions/workflows/check.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-20232A?logo=react&logoColor=61DAFB)
![TypeScript 5](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)
![PostgreSQL 18](https://img.shields.io/badge/PostgreSQL-18-4169E1?logo=postgresql&logoColor=white)

[Özellikler](#-özellikler) · [Hızlı başlangıç](#-hızlı-başlangıç) · [Mimari](#-mimari) · [Doğrulama](#-doğrulama) · [Belgeler](#-belgeler)

</div>

---

Hedef gerçekleşmesi elle girilmez, zincirden akar. Teklif kazanılınca iş açılır, iş gelir planına dağılır,
tahsil edilen her satır karnede hedefin karşısına yazılır.

```mermaid
flowchart LR
    T["Teklif"] -->|kazanıldı| I["İş"]
    I -->|dağıtım| G["Gelir planı"]
    G -->|tahsilat| R["Gerçekleşme"]
    R -->|karşılaştırma| H["Hedef"]
```

Ürün bir CRM ya da muhasebe programı değildir: iletişim geçmişi, fatura ve KDV tutmaz.

## ✨ Özellikler

| Alan | Neler var |
|---|---|
| **Karne** | Çeyrek hedefi ve gerçekleşme, açık teklif hattı, gelir−gider, geciken tahsilat, 12 aylık projeksiyon |
| **Teklifler** | Silinmeyen revizyon zinciri, durum akışı, kazanma oranı ve kayıp nedenleri |
| **Müşteriler** | Hafif müşteri kartı, etiketler ve etikete göre süzme |
| **Müşteri onayı** | Girişsiz, süreli bağlantıdan teklif görüntüleme ve onay; onay işi kendiliğinden açar |
| **İşler ve gelir planı** | Tek seferlik, eşit taksitli, aylık (bitişli ya da süresiz) ve elle düzenlenen dağıtım |
| **Tahsilat** | Kısmi tahsilat, geri alma, geciken satırların izlenmesi |
| **Giderler** | Kuruma ait kategoriler, tek seferlik ve aylık giderler |
| **Hedefler** | Aylık hedef, çeyrek ve yıl toplamı, değişiklik tarihçesi |
| **Excel'den aktarım** | Müşteri, açık teklif ve gider için şablon, önizleme ve satır bazında hata listesi |
| **Kullanıcılar** | Bağlantıyla davet, dört rol, parola sıfırlama, hesap kilidi |

## 🚀 Hızlı başlangıç

**Gerekenler:** .NET SDK 10 · Node 24 (corepack açık) · Docker

**1. Ortam dosyasını hazırlayın.** `.env` repoya girmez; değerlerin açıklaması dosyanın içindedir.

```sh
cp .env.example .env
```

`.env` içindeki değerleri doldurun. Bağlantı dizesindeki `Password`, `POSTGRES_PASSWORD` ile aynı olmalıdır.

**2. Veritabanını ve API'yi başlatın.** İlk komut PostgreSQL 18'i açar, ikincisi `.env` değerlerini ortama aktarır,
üçüncüsü API'yi <http://localhost:5080> adresinde çalıştırır. API açılışta migration'ları ve demo verisini uygular.

```sh
docker compose up -d --wait
set -a; . ./.env; set +a
dotnet run --project src/Scorecard.Api
```

**3. Arayüzü ikinci bir terminalde başlatın.**

```sh
cd web
corepack pnpm install
corepack pnpm dev
```

**4. <http://localhost:5173> adresinde giriş yapın.** Bütün demo kullanıcıların parolası, `.env` içindeki
`Seed__Password` değeridir.

| Rol | Boreas Mühendislik A.Ş. | Kuzey Enerji A.Ş. |
|---|---|---|
| Sahip | `selim@boreas.test` | `kerem@kuzey.test` |
| Satış | `asli@boreas.test`, `ozan@boreas.test` | `elif@kuzey.test` |
| Finans | `murat@boreas.test` | `can@kuzey.test` |
| Görüntüleyici | `deniz@boreas.test` | `ayse@kuzey.test` |

> [!WARNING]
> Bu sürüm production'a çıkmaz. Demo verisi yalnız Development ortamında oluşur. Güvenlik kuralları ve
> production ön koşulu: [docs/security.md](docs/security.md).

## 🏗 Mimari

Tek parça deploy edilen modüler monolit: Clean Architecture katmanları ve CQRS. Kiracılar aynı veritabanını
paylaşır, veriler satır bazında ayrılır.

```text
src/
├── Scorecard.Domain           İş kuralları, varlıklar, Money ve Period
├── Scorecard.Application      Komutlar ve sorgular; doğrulama, yetki, kiracı bağlamı
├── Scorecard.Infrastructure   EF Core, PostgreSQL, Excel, kimlik altyapısı
├── Scorecard.Api              İç HTTP API ve uygulamanın başlangıç noktası
└── Scorecard.PublicQuotes     Müşterinin girişsiz teklif onayı uçları
web/                           React arayüzü
tests/                         Birim, mimari ve entegrasyon testleri
```

Gerekçeler: [ADR 0001: modüler monolit](docs/decisions/0001-modular-monolith-clean-architecture.md) ·
[ADR 0002: satır bazlı kiracı izolasyonu](docs/decisions/0002-row-level-tenancy.md)

## ✅ Doğrulama

| Komut | Kapsam |
|---|---|
| `./scripts/check --fast` | İç döngü: build, format, birim ve mimari testler, web typecheck/lint/test |
| `./scripts/check` | Tam sözleşme: ek olarak entegrasyon testleri (Docker) ve bağımlılık taraması |

CI, her push ve pull request'te tam sözleşmeyi koşar.

## 📚 Belgeler

| Konu | Dosya |
|---|---|
| Alan dili ve iş kuralları | [docs/domain.md](docs/domain.md) |
| Mimari ve sınırlar | [docs/architecture.md](docs/architecture.md) |
| Güvenlik ve rol matrisi | [docs/security.md](docs/security.md) |
| Kod kuralları | [docs/conventions.md](docs/conventions.md) |
| Test kuralları | [docs/testing.md](docs/testing.md) |
| Branch, commit ve PR kuralları | [docs/git.md](docs/git.md) |
| Yayımlanan spec'ler | [specs/done/](specs/done/) |

## 🤝 Geliştirme süreci

Proje ANEW v2.3.2 ile yürür: önce spec, sonra plan, sonra kod; her değişikliği bağımsız bir inceleme izler.
Katkıya başlamadan önce [AGENTS.md](AGENTS.md) dosyasını okuyun.
