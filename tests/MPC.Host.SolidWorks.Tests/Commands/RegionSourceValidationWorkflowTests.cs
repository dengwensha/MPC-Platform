using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using MPC.Contracts;
using MPC.Host.SolidWorks.Commands;
using Xunit;

namespace MPC.Host.SolidWorks.Tests.Commands;

public sealed class RegionSourceValidationWorkflowTests
{
    private static string Hash(string path)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    private static RegionSourceValidationHostCommandResult Match(RegionSourceValidationRequest request) =>
        new RegionSourceValidationHostCommandResult(RegionSourceHostStatus.SourceLinkMatched,
            workerResult: new RegionSourceValidationResult("1.1", request.RequestId,
                WorkerOperationKind.ValidateRegionSource, RegionSourceValidationOutcome.SourceLinkMatched));

    [Fact]
    public void CancelFile_DoesNotReadOrExecute()
    {
        var interaction = new FakeInteraction();
        int calls = 0;
        new RegionSourceValidationWorkflow(interaction, r => { calls++; return Match(r); }).Run();
        Assert.Equal(0, calls);
        Assert.Equal(0, interaction.FaceCalls);
        Assert.Empty(interaction.Messages);
    }

    [Fact]
    public void CancelFace_DoesNotExecuteOrDisplaySuccess()
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path, Face = null };
            int calls = 0;
            new RegionSourceValidationWorkflow(interaction, r => { calls++; return Match(r); }).Run();
            Assert.Equal(0, calls);
            Assert.Empty(interaction.Messages);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("#0")]
    [InlineData("#08")]
    [InlineData("#-1")]
    [InlineData("8")]
    [InlineData("#8 ")]
    [InlineData("#８")]
    public void InvalidFace_NeverLaunchesWorker(string face)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path, Face = face };
            int calls = 0;
            new RegionSourceValidationWorkflow(interaction, r => { calls++; return Match(r); }).Run();
            Assert.Equal(0, calls);
            Assert.True(Assert.Single(interaction.Errors));
        }
    }

    [Fact]
    public void CapturedRequest_BindsFileHashFaceAndNarrowRequirement()
    {
        using (var file = new TempFile())
        {
            string expected = Hash(file.Path);
            var interaction = new FakeInteraction { FilePath = file.Path };
            RegionSourceValidationRequest? captured = null;
            new RegionSourceValidationWorkflow(interaction, r => { captured = r; return Match(r); }).Run();
            Assert.NotNull(captured);
            Assert.Equal("1.1", captured!.ContractVersion);
            Assert.True(Guid.TryParse(captured.RequestId, out _));
            Assert.Equal(file.Path, captured.InputArtifactPath);
            Assert.Equal("#8", captured.SourceFaceId);
            Assert.Equal(expected, captured.ExpectedDocumentSha256);
            Assert.Equal(expected, interaction.PromptHash);
            Assert.Equal(RegionSourceValidationRequirement.SourceLinkOnly, captured.Requirement);
            Assert.False(Assert.Single(interaction.Errors));
            string message = Assert.Single(interaction.Messages);
            Assert.Contains("fiziksel uygunluk onayı değildir", message);
            Assert.Contains("içerik özeti eşleşti", message);
            Assert.Contains("Desteklenen düzlemsel STEP yüzü oluşturuldu: #8", message);
            Assert.Contains("süreklilik doğrulanmadı", message);
            Assert.DoesNotContain("Dosya/yüz bağlantısı eşleşti", message);
        }
    }

    [Fact]
    public void MissingFile_ShowsErrorWithoutPromptingForFace()
    {
        var interaction = new FakeInteraction { FilePath = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".step") };
        int calls = 0;
        new RegionSourceValidationWorkflow(interaction, r => { calls++; return Match(r); }).Run();
        Assert.Equal(0, calls);
        Assert.Equal(0, interaction.FaceCalls);
        Assert.True(Assert.Single(interaction.Errors));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-id")]
    [InlineData("wrong-code")]
    public void InconsistentMatchedResult_NeverDisplaysSuccess(string scenario)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path };
            new RegionSourceValidationWorkflow(interaction, r =>
                new RegionSourceValidationHostCommandResult(RegionSourceHostStatus.SourceLinkMatched,
                    workerResult: scenario == "missing" ? null :
                        new RegionSourceValidationResult("1.1",
                            scenario == "wrong-id" ? Guid.NewGuid().ToString("D") : r.RequestId,
                            WorkerOperationKind.ValidateRegionSource,
                            scenario == "wrong-code" ? RegionSourceValidationOutcome.MaterialSideUnverified :
                                RegionSourceValidationOutcome.SourceLinkMatched))).Run();
            Assert.True(Assert.Single(interaction.Errors));
            Assert.Contains("Yanıt doğrulanamadı", Assert.Single(interaction.Messages));
        }
    }

    [Theory]
    [InlineData(4, "içerik özeti")]
    [InlineData(2, "hangi koşulun başarısız olduğunu ayırmaz")]
    [InlineData(8, "isteği kabul edilmedi")]
    [InlineData(3, "kimliği doğrulanamadı")]
    [InlineData(5, "beklenen kimlikle eşleşmedi")]
    [InlineData(6, "bağımsız doğrulama bulunmuyor")]
    public void BlockedResult_ShowsReasonWithoutGrantingApproval(int outcome, string expected)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path };
            new RegionSourceValidationWorkflow(interaction, r =>
                new RegionSourceValidationHostCommandResult(RegionSourceHostStatus.Blocked,
                    workerResult: new RegionSourceValidationResult("1.1", r.RequestId,
                        WorkerOperationKind.ValidateRegionSource, (RegionSourceValidationOutcome)outcome))).Run();
            Assert.True(Assert.Single(interaction.Errors));
            string message = Assert.Single(interaction.Messages);
            Assert.Contains(expected, message);
            Assert.DoesNotContain(((RegionSourceValidationOutcome)outcome).ToString(), message);
            Assert.DoesNotContain("Dosyanın değişmediğini ve STEP yüz kimliğini kontrol edin.", message);
        }
    }

    [Fact]
    public void CallbackProxy_ExposesNewCallbackAndRemainsDisabledWhenDisconnected()
    {
        var proxy = new SolidWorksAddinCallbackProxy(new SolidWorksAddin());
        Assert.Equal(0, proxy.CanValidateStepSource());
        Assert.Equal(0, proxy.CanImportStep());
        proxy.OnValidateStepSource();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Workflow_ToRealWorker_UsesPrePromptSnapshot(bool changeDuringPrompt)
    {
        string golden = System.IO.Path.Combine(AppContext.BaseDirectory,
            "TestData", "Step", "Golden", "T001_PRISM.step");
        string copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".step");
        try
        {
            File.Copy(golden, copy);
            var interaction = new FakeInteraction { FilePath = copy };
            interaction.BeforeFaceReturn = () =>
            {
                if (changeDuringPrompt) File.AppendAllText(copy, Environment.NewLine);
            };
            var command = new RegionSourceValidationHostCommand();
            new RegionSourceValidationWorkflow(interaction,
                r => command.Execute(Worker(), r, 30000)).Run();
            Assert.Equal(changeDuringPrompt, Assert.Single(interaction.Errors));
            Assert.Contains(changeDuringPrompt ? "içerik özeti istem öncesi alınan özetle eşleşmedi" : "Desteklenen düzlemsel STEP yüzü oluşturuldu",
                Assert.Single(interaction.Messages));
        }
        finally { File.Delete(copy); }
    }


    [Theory]
    [InlineData(0, "isteği geçersiz")]
    [InlineData(3, "başlatılamadı")]
    [InlineData(4, "zaman aşımına")]
    [InlineData(5, "tamamlandığı doğrulanamadı")]
    [InlineData(6, "Yanıt doğrulanamadı")]
    [InlineData(7, "içe aktarma işlemi tamamlanamadı")]
    [InlineData(8, "aktarılırken hata")]
    public void HostFailure_TakesPrecedenceOverAttachedWorkerReason(int status, string expected)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path };
            new RegionSourceValidationWorkflow(interaction, r =>
                new RegionSourceValidationHostCommandResult((RegionSourceHostStatus)status,
                    workerResult: new RegionSourceValidationResult("1.1", r.RequestId,
                        WorkerOperationKind.ValidateRegionSource,
                        RegionSourceValidationOutcome.MissingRegion))).Run();
            Assert.True(Assert.Single(interaction.Errors));
            string message = Assert.Single(interaction.Messages);
            Assert.Contains(expected, message);
            Assert.DoesNotContain("hangi koşulun başarısız olduğunu ayırmaz", message);
            Assert.DoesNotContain(((RegionSourceHostStatus)status).ToString(), message);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UntrustedOrContradictoryBlockedReply_ShowsUnverifiedResponse(bool wrongId)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path };
            new RegionSourceValidationWorkflow(interaction, r =>
                new RegionSourceValidationHostCommandResult(RegionSourceHostStatus.Blocked,
                    workerResult: new RegionSourceValidationResult("1.1",
                        wrongId ? Guid.NewGuid().ToString("D") : r.RequestId,
                        WorkerOperationKind.ValidateRegionSource,
                        wrongId ? RegionSourceValidationOutcome.MissingRegion :
                            RegionSourceValidationOutcome.SourceLinkMatched))).Run();
            Assert.True(Assert.Single(interaction.Errors));
            Assert.Contains("Yanıt doğrulanamadı", Assert.Single(interaction.Messages));
        }
    }

    [Fact]
    public void UnexpectedCommandFailure_ReachesCallbackWithOriginalRequestId()
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            using (var file = new TempFile())
            {
                var interaction = new FakeInteraction { FilePath = file.Path };
                var callback = new RegionSourceValidationCallback(new HostFailureLog(folder));
                string? captured = null;
                int errors = 0;
                callback.Run(() => new RegionSourceValidationWorkflow(interaction, request =>
                {
                    captured = request.RequestId;
                    callback.RequestId = request.RequestId;
                    throw new InvalidOperationException("unexpected command failure");
                }).Run(), () => errors++);
                Assert.Equal(1, errors);
                Assert.Empty(interaction.Messages);
                Assert.False(string.IsNullOrWhiteSpace(captured));
                using var json = System.Text.Json.JsonDocument.Parse(
                    File.ReadAllText(System.IO.Path.Combine(folder, "host-last-failure.json")));
                Assert.Equal(captured, json.RootElement.GetProperty("RequestId").GetString());
                Assert.Contains("unexpected command failure",
                    json.RootElement.GetProperty("ExceptionDetails").GetString());
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData(ResourceFailure.MemoryCode, "Bellek yetersiz")]
    [InlineData(ResourceFailure.StackCode, "Model işleme kapasitesi aşıldı")]
    public void ResourceFailure_ShowsClearTurkishErrorWithoutApproval(string code, string expected)
    {
        using (var file = new TempFile())
        {
            var interaction = new FakeInteraction { FilePath = file.Path };
            new RegionSourceValidationWorkflow(interaction, _ =>
                new RegionSourceValidationHostCommandResult(RegionSourceHostStatus.WorkerFailed, code)).Run();
            Assert.True(Assert.Single(interaction.Errors));
            string message = Assert.Single(interaction.Messages);
            Assert.Equal("Kaynak yüz kontrolü onay üretmedi." + Environment.NewLine +
                ResourceFailure.TurkishMessage(code), message);
            Assert.Contains(expected, message);
            Assert.Contains("Geçerli sonuç oluşturulmadı", message);
            Assert.Contains(code, message);
            Assert.DoesNotContain("STEP içe aktarma işlemi tamamlanamadı", message);
        }
    }

    private static string Worker()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "src", "MPC.sln")))
            directory = directory.Parent;
        if (directory is null) throw new DirectoryNotFoundException("MPC root");
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        string path = System.IO.Path.Combine(directory.FullName, "src", "MPC.Worker", "bin",
            "x64", configuration, "net8.0", "MPC.Worker.exe");
        Assert.True(File.Exists(path), path);
        return path;
    }

    private sealed class FakeInteraction : IRegionSourceValidationInteraction
    {
        internal string? FilePath;
        internal string? Face = "#8";
        internal int FaceCalls;
        internal string? PromptHash;
        internal Action? BeforeFaceReturn;
        internal readonly List<string> Messages = new List<string>();
        internal readonly List<bool> Errors = new List<bool>();
        public string? ChooseStepFile() => FilePath;
        public string? ChooseSourceFace(string filePath, string fingerprint)
        {
            FaceCalls++;
            PromptHash = fingerprint;
            BeforeFaceReturn?.Invoke();
            return Face;
        }
        public void ShowResult(string message, bool isError)
        {
            Messages.Add(message);
            Errors.Add(isError);
        }
    }

    private sealed class TempFile : IDisposable
    {
        internal readonly string Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".step");
        internal TempFile() { File.WriteAllText(Path, "controlled hash bytes"); }
        public void Dispose() { File.Delete(Path); }
    }
}
