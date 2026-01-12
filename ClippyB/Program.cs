using Azure.Messaging.ServiceBus;
using ClippyB.Arguments;
using ClippyB.Messages;
using CommandLine;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TextCopy;

JsonSerializerOptions jsonOptions = new JsonSerializerOptions()
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
};

var options = Parser.Default.ParseArguments<ClippyArgs>(args);

if (options.Errors.Any())
{
    Console.WriteLine("Error parsing command line arguments:");
    Console.ForegroundColor = ConsoleColor.DarkRed;
    options.Errors.ToList().ForEach(error =>
    {
        Console.WriteLine(error.ToString());
    });
    return;
}

var aes = Aes.Create();
aes.Padding = PaddingMode.PKCS7;

var encryptionKey = await File.ReadAllBytesAsync(options.Value.EncryptionKeyPath);

aes.Key = encryptionKey;

var serviceBus = new ServiceBusClient(options.Value.MessageBusConnectionString);
var receiver = serviceBus.CreateReceiver("clippy-queue");

if (options.Value.TestMode)
{
    _ = Task.Run(async () => await SendMessages(serviceBus, aes, encryptionKey));
}

while (true)
{
    var message = await receiver.ReceiveMessageAsync();
    if (message is null)
    {
        continue;
    }
    await receiver.CompleteMessageAsync(message);
    var body = message.Body.ToObjectFromJson<ClippyMessage>(jsonOptions);

    if (body is null)
    {
        Console.ForegroundColor = ConsoleColor.DarkYellow;
        Console.WriteLine("Could not parse body from message, ignoring...");
        continue;
    }

    var memoryStream = new MemoryStream(Convert.FromBase64String(body.EncryptedData));

    byte[] iv = new byte[aes.IV.Length];

    memoryStream.ReadExactly(iv, 0, iv.Length);

    string decryptedData;

    using (var cryptoStream = new CryptoStream(memoryStream, aes.CreateDecryptor(encryptionKey, iv), CryptoStreamMode.Read))
    {
        using var streamReader = new StreamReader(cryptoStream, Encoding.UTF8);
        decryptedData = await streamReader.ReadToEndAsync();
    }

    ClipboardService.SetText(decryptedData);
}

async Task SendMessages(ServiceBusClient serviceBus, Aes aes, byte[] key)
{
    var sender = serviceBus.CreateSender("clippy-queue");
    while (true)
    {
        try
        {
            aes.GenerateIV();
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("Type something to send:");
            string? data = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(data))
            {
                continue;
            }
            var encryptedData = await Encrypt(data, aes, key);

            var body = new ClippyMessage
            {
                Source = "IphoneAlan",
                EncryptedData = Convert.ToBase64String(encryptedData)
            };
            byte[] bodyBin = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body, jsonOptions));
            var message = new ServiceBusMessage()
            {
                Body = new BinaryData(bodyBin)
            };
            await sender.SendMessageAsync(message);
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.DarkRed;
            Console.WriteLine(ex.Message);
            Console.WriteLine(ex.StackTrace);
        }
    }
}

async Task<byte[]> Encrypt(string data, Aes aes, byte[] key)
{
    using MemoryStream encryptStream = new();
    await encryptStream.WriteAsync(aes.IV);
    using (var cryptoStream = new CryptoStream(encryptStream, aes.CreateEncryptor(aes.Key, aes.IV), CryptoStreamMode.Write))
    {
        using var streamWriter = new StreamWriter(cryptoStream, Encoding.UTF8);
        await streamWriter.WriteAsync(data);
    }

    return encryptStream.ToArray();
}