using Ledge.Core.Services;
using Xunit;

public class SearchTests
{
    [Fact]
    public void KeywordsAndFusionPreserveLiteralIdentifiersAndDeduplicateNotes()
    {
        SearchDocument[] docs = [new("a", "Invoice INV-2026-118\nSend to accounts@example.com"), new("b", "Invoices\nInvoice payment invoice reference"), new("c", "Recruiter call checklist\nReview your CV and prepare questions")];
        Assert.Empty(KeywordSearch.Rank(docs, " \t"));
        Assert.Equal("a", KeywordSearch.Rank(docs, "INV-2026-118")[0].Id);
        Assert.True(KeywordSearch.Rank(docs, "accounts@example.com")[0].Literal);
        Assert.Equal("b", KeywordSearch.Rank(docs, "payment invoices")[0].Id);
        var fused = KeywordSearch.Fuse(KeywordSearch.Rank(docs, "INV-2026-118"), [new("c", .9, "Review your CV"), new("a", .8, "Invoice")]);
        Assert.Equal("a", fused[0].Id);
        Assert.Equal(fused.Length, fused.Select(h => h.Id).Distinct().Count());
        Assert.Contains("needle", KeywordSearch.Excerpt(new string('x', 400) + "needle", "needle"));
    }
}
