namespace Orchestra.Infrastructure.Services;

public class AzureOpenAISettings
{
    public const string SectionName = "AzureOpenAI";
    public int NetworkTimeoutSeconds { get; set; } = 600;
}
