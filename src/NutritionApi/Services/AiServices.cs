using System.Text.Json;
using System.Text.Json.Serialization;

namespace NutritionApi.Services;

// ---------- LLM (text/voice -> diary items) ----------
public class ParsedFoodItem
{
    public string Name { get; set; } = "";
    public double Grams { get; set; }
    public Guid? ProductId { get; set; }
    public double Kcal { get; set; }
    public double ProteinG { get; set; }
    public double CarbsG { get; set; }
    public double FatG { get; set; }
    public double FiberG { get; set; }
    public double SugarG { get; set; }
    public double SaltG { get; set; }
}

public interface ILlmService
{
    /// <summary>Parse free text (or a transcript of audio) into proposed food items for client confirmation.</summary>
    Task<List<ParsedFoodItem>> ParseAsync(string text, Guid userId, CancellationToken ct = default);
}

/// <summary>Dev mock: deterministic keyword-based parser. Replace with real LLM in prod.</summary>
public class MockLlmService : ILlmService
{
    private static readonly Dictionary<string, (double Kcal, double P, double C, double F, double Fiber, double Sugar, double Salt)> s_db =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["apple"] = (95, 0.5, 25, 0.3, 4.4, 19, 0.002),
            ["banana"] = (105, 1.3, 27, 0.4, 3.1, 14, 0.001),
            ["chicken breast"] = (165, 31, 0, 3.6, 0, 0, 0.07),
            ["rice"] = (130, 2.7, 28, 0.3, 0.4, 0.1, 0),
            ["oats"] = (389, 16.9, 66.3, 6.9, 10.6, 1.0, 0.01),
            ["egg"] = (143, 12.6, 0.7, 9.5, 0, 0.7, 0.1),
            ["bread"] = (265, 9, 49, 3.2, 5, 5, 1.2),
            ["milk"] = (50, 3.3, 4.8, 1.8, 0, 4.8, 0.1),
        };

    public Task<List<ParsedFoodItem>> ParseAsync(string text, Guid userId, CancellationToken ct = default)
    {
        var result = new List<ParsedFoodItem>();
        var lower = text.ToLowerInvariant();
        foreach (var (name, m) in s_db)
        {
            if (!lower.Contains(name)) continue;
            // crude grams extraction: "200g chicken" -> 200
            var grams = 100.0;
            var idx = lower.IndexOf(name, StringComparison.Ordinal);
            var before = lower[..idx];
            var mNum = System.Text.RegularExpressions.Regex.Match(before, @"(\d+(?:[.,]\d+)?)\s*(g|gram)");
            if (mNum.Success) grams = double.Parse(mNum.Groups[1].Value.Replace(',', '.'));
            var f = grams / 100.0;
            result.Add(new ParsedFoodItem
            {
                Name = $"{grams:0.#} g {name}",
                Grams = grams,
                Kcal = m.Kcal * f,
                ProteinG = m.P * f,
                CarbsG = m.C * f,
                FatG = m.F * f,
                FiberG = m.Fiber * f,
                SugarG = m.Sugar * f,
                SaltG = m.Salt * f,
            });
        }
        if (result.Count == 0)
            result.Add(new ParsedFoodItem { Name = text.Length > 60 ? text[..60] : text, Grams = 100, Kcal = 250, ProteinG = 10, CarbsG = 30, FatG = 8 });
        return Task.FromResult(result);
    }
}

// ---------- Vision OCR (label photos) ----------
public class OcrNutrients
{
    public string? ProductName { get; set; }
    public string? Brand { get; set; }
    public double? Kcal { get; set; }
    public double? ProteinG { get; set; }
    public double? CarbsG { get; set; }
    public double? FatG { get; set; }
    public double? FiberG { get; set; }
    public double? SugarG { get; set; }
    public double? SaltG { get; set; }
    public double? ServingG { get; set; }
}

public interface IVisionOcrService
{
    Task<OcrNutrients> ExtractLabelAsync(string s3KeyOrUrl, CancellationToken ct = default);
}

/// <summary>Dev mock: returns a deterministic placeholder. Replace with real vision model in prod.</summary>
public class MockVisionOcrService : IVisionOcrService
{
    public Task<OcrNutrients> ExtractLabelAsync(string s3KeyOrUrl, CancellationToken ct = default) =>
        Task.FromResult(new OcrNutrients
        {
            ProductName = "Scanned product (mock OCR)",
            Brand = "MockBrand",
            Kcal = 250,
            ProteinG = 12,
            CarbsG = 30,
            FatG = 9,
            FiberG = 3,
            SugarG = 6,
            SaltG = 1.1,
            ServingG = 50,
        });
}

// ---------- OTP / message sender ----------
public interface IMessageSender
{
    Task SendEmailAsync(string to, string subject, string body);
    Task SendSmsAsync(string phone, string body);
}

/// <summary>Dev mock: logs instead of sending. Plug real SendGrid/SNS in prod.</summary>
public class LoggingMessageSender : IMessageSender
{
    private readonly ILogger<LoggingMessageSender> _logger;
    public LoggingMessageSender(ILogger<LoggingMessageSender> logger) => _logger = logger;
    public Task SendEmailAsync(string to, string subject, string body)
    { _logger.LogInformation("EMAIL to={To} subject={Subject} body={Body}", to, subject, body); return Task.CompletedTask; }
    public Task SendSmsAsync(string phone, string body)
    { _logger.LogInformation("SMS to={Phone} body={Body}", phone, body); return Task.CompletedTask; }
}
