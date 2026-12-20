# ADR 0001 — Modüler monolit, Clean Architecture ve CQRS

- Status: Accepted
- Date: 2026-12-20

## Context
Şirket Karnesi, 5–100 kişilik KOBİ'ler için çok kiracılı bir SaaS ürünüdür. v1 hedefi kurum
başına ≤10 kullanıcı ve ≤2.000 teklif/yıl. Domain kuralları (revizyon salt-ekleme, durum
makineleri, dağıtım ve yuvarlama, hedef sürümleme) ürünün çekirdeğidir ve çerçeveden bağımsız
test edilmelidir. Brief §8 Clean Architecture + CQRS ve her komut/sorguda ortak bir pipeline
(doğrulama → RBAC → tenant → telemetri → önbellek) istiyor.

## Decision
Tek deploy edilen bir modüler monolit kuruyoruz: `Scorecard.Domain`, `Scorecard.Application`
(feature klasörleri, CQRS), `Scorecard.Infrastructure`, `Scorecard.Api` ve aynı process'te ayrı
proje olarak `Scorecard.PublicQuotes`. CQRS dağıtıcısı olarak `Mediator` (martinothamar, MIT,
source-generated) kullanıyoruz.

## Consequences
- Kazanç: tek deploy, tek veritabanı transaction'ı (teklif→iş dönüşümü atomik), düşük operasyon
  maliyeti; domain kuralları çerçevesiz unit testlerle kanıtlanır; sınırlar mimari testlerle zorlanır.
- Maliyet: modül sınırları derleyiciyle değil testlerle korunur; public yüzey iç API ile aynı
  process'te çalıştığı için bir çökme ikisini birden etkiler.

## Alternatives considered
- **Mikroservisler:** bu ölçekte operasyon ve dağıtık transaction maliyeti hiçbir şey kazandırmaz.
- **Katmansız tek proje:** domain kurallarını çerçeveye bağlar, brief §8 ile çelişir.
- **MediatR:** 2025'te ticari lisansa geçti; bağımlılık politikası (`docs/security.md`) ticari lisansı dışlar.
- **PublicQuotes ayrı host:** daha iyi izolasyon, ama v1'de ikinci deploy ve konfigürasyon maliyeti.

## Revisit triggers
- Public uçta yük veya saldırı iç API'yi etkilerse → PublicQuotes'u ayrı host'a taşı.
- Kurum başına kullanıcı sayısı veya veri hacmi v1 hedeflerinin 10 katını aşarsa.
