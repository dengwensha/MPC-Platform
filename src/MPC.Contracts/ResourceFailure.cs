namespace MPC.Contracts;

// Negative process signals only: no new result schema fields or OS limit proof.
public static class ResourceFailure
{
    public const int MemoryExitCode = 20;
    public const int StackExitCode = 21;
    public const string MemoryCode = "MPC-RES-MEM-001";
    public const string StackCode = "MPC-RES-STACK-001";

    public static string? CodeForExit(int? exitCode) => exitCode switch
    {
        MemoryExitCode => MemoryCode,
        StackExitCode => StackCode,
        _ => null
    };

    public static bool IsKnownCode(string? code) => code == MemoryCode || code == StackCode;

    public static string EnglishMessage(string code) => code switch
    {
        MemoryCode => "Not enough memory to process the model. No usable result was produced. Try a smaller model or close other applications. Reference: " + MemoryCode,
        StackCode => "Model processing capacity exceeded. No usable result was produced. Try a simpler model. Reference: " + StackCode,
        _ => "Model processing could not be verified."
    };

    public static string TurkishMessage(string code) => code switch
    {
        MemoryCode => "Bellek yetersiz. Geçerli sonuç oluşturulmadı. Daha küçük bir model kullanmayı veya diğer uygulamaları kapatmayı deneyin. Kod: " + MemoryCode,
        StackCode => "Model işleme kapasitesi aşıldı. Geçerli sonuç oluşturulmadı. Daha basit bir modelle deneyin. Kod: " + StackCode,
        _ => "Model işleme sonucu doğrulanamadı."
    };
}
