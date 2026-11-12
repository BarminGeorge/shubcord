namespace app.Application.Configuration;

public sealed class InviteOptions
{
    public const string SectionName = "Invites";

    public const int DefaultCodeLength = 10;

    public const int DefaultMaxCodeGenerationAttempts = 5;

    public const string DefaultCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public int CodeLength { get; set; } = DefaultCodeLength;

    public int MaxCodeGenerationAttempts { get; set; } = DefaultMaxCodeGenerationAttempts;

    public string CodeAlphabet { get; set; } = DefaultCodeAlphabet;
}
