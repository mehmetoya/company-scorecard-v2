namespace Scorecard.Domain.Quotes;

/// <summary>BR-2: TASLAK → GÖNDERİLDİ ⇄ REVİZYONDA → KAZANILDI | KAYBEDİLDİ | VAZGEÇİLDİ.</summary>
public enum QuoteStatus
{
    Draft = 1,
    Sent = 2,
    InRevision = 3,
    Won = 4,
    Lost = 5,
    Abandoned = 6,
}

public static class QuoteStatusExtensions
{
    public static bool IsOpen(this QuoteStatus status) => status is QuoteStatus.Draft or QuoteStatus.Sent or QuoteStatus.InRevision;
}
