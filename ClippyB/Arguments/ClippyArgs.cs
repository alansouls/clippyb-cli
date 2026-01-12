using CommandLine;

namespace ClippyB.Arguments;

public class ClippyArgs
{
    [Option(Required = true, HelpText = "Source parameter to be allowed to be copied")]
    public required string AllowedSources { get; set; }

    [Option(Required = true, HelpText = "The path to the encryption key.")]
    public required string EncryptionKeyPath { get; set; }

    [Option(Required = true, HelpText = "The message bus connection string.")]
    public required string MessageBusConnectionString { get; set; }

    [Option(Required = false, HelpText = "Enable console to send messages")]
    public bool TestMode { get; set; }
}
