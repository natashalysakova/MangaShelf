namespace MangaShelf.BL.Dto;

public class ParserUrlProposalDto
{
    public Guid Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public string SubmittedByIdentityUserId { get; set; } = string.Empty;
    public DateTimeOffset SubmittedAt { get; set; }
}