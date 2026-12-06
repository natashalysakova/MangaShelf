namespace MangaShelf.DAL.Models;

public class ParserUrlProposal : BaseEntity
{
    public required string Url { get; set; }
    public required string SubmittedByIdentityUserId { get; set; }
    public ParserUrlProposalStatus Status { get; set; } = ParserUrlProposalStatus.Pending;
    public string? ReviewedByIdentityUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewComment { get; set; }
}

public enum ParserUrlProposalStatus
{
    Pending = 0,
    Rejected = 1
}