using System.Text;
using MPC.Connectors.Results;
using MPC.Connectors.Step.Readers;

namespace MPC.Tests.Connectors;

public sealed class StepHeaderReaderTests
{
    [Fact]
    public void Read_WithValidStepHeader_ReturnsSucceededResult()
    {
        var filePath = CreateTemporaryStepFile(
            """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(
                ('ISO 10303-21'),
                '2;1');
            FILE_NAME(
                'GoldenPart.step',
                '2026-07-14T22:00:00',
                ('MPC'),
                ('MPC Platform'),
                'MPC STEP Writer',
                'MPC Platform',
                '');
            FILE_SCHEMA(
                ('AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF'));
            ENDSEC;
            DATA;
            ENDSEC;
            END-ISO-10303-21;
            """);

        try
        {
            var reader = new StepHeaderReader();

            var result = reader.Read(filePath);

            Assert.Equal(
                CadConnectorResultStatus.Succeeded,
                result.Status);

            Assert.NotNull(result.Value);

            Assert.Equal(
                "GoldenPart.step",
                result.Value.FileName);

            Assert.Equal(
                "2;1",
                result.Value.ImplementationLevel);

            Assert.Single(result.Value.Descriptions);
            Assert.Single(result.Value.Schemas);

            Assert.Equal(
                "AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF",
                result.Value.Schemas[0]);

            Assert.Empty(result.Diagnostics);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Read_WithEscapedApostrophe_DecodesStepString()
    {
        var filePath = CreateTemporaryStepFile(
            """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(('Author''s model'),'2;1');
            FILE_NAME(
                'GoldenPart.step',
                '',
                ('MPC'),
                ('MPC'),
                '',
                '',
                '');
            FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));
            ENDSEC;
            DATA;
            ENDSEC;
            END-ISO-10303-21;
            """);

        try
        {
            var reader = new StepHeaderReader();

            var result = reader.Read(filePath);

            Assert.Equal(
                CadConnectorResultStatus.Succeeded,
                result.Status);

            Assert.Equal(
                "Author's model",
                result.Value!.Descriptions[0]);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Read_WithMissingFile_ReturnsFailedResult()
    {
        var reader = new StepHeaderReader();

        var result = reader.Read(
            Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid():N}.step"));

        Assert.Equal(
            CadConnectorResultStatus.Failed,
            result.Status);

        Assert.Null(result.Value);
        Assert.Single(result.Diagnostics);

        Assert.Equal(
            "STEP_FILE_NOT_FOUND",
            result.Diagnostics[0].Code);
    }

    [Fact]
    public void Read_WithUnsupportedExtension_ReturnsFailedResult()
    {
        var filePath =
            Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid():N}.txt");

        File.WriteAllText(
            filePath,
            "ISO-10303-21;");

        try
        {
            var reader = new StepHeaderReader();

            var result = reader.Read(filePath);

            Assert.Equal(
                CadConnectorResultStatus.Failed,
                result.Status);

            Assert.Equal(
                "STEP_FILE_EXTENSION_UNSUPPORTED",
                result.Diagnostics[0].Code);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Read_WithoutHeaderSection_ReturnsFailedResult()
    {
        var filePath = CreateTemporaryStepFile(
            """
            ISO-10303-21;
            DATA;
            ENDSEC;
            END-ISO-10303-21;
            """);

        try
        {
            var reader = new StepHeaderReader();

            var result = reader.Read(filePath);

            Assert.Equal(
                CadConnectorResultStatus.Failed,
                result.Status);

            Assert.Equal(
                "STEP_HEADER_NOT_FOUND",
                result.Diagnostics[0].Code);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Read_WithoutFileSchema_ReturnsFailedResult()
    {
        var filePath = CreateTemporaryStepFile(
            """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(('ISO 10303-21'),'2;1');
            FILE_NAME(
                'GoldenPart.step',
                '',
                ('MPC'),
                ('MPC'),
                '',
                '',
                '');
            ENDSEC;
            DATA;
            ENDSEC;
            END-ISO-10303-21;
            """);

        try
        {
            var reader = new StepHeaderReader();

            var result = reader.Read(filePath);

            Assert.Equal(
                CadConnectorResultStatus.Failed,
                result.Status);

            Assert.Equal(
                "STEP_HEADER_PARSE_FAILED",
                result.Diagnostics[0].Code);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    [InlineData("utf-32")]
    public void ReadCaptured_MatchesPathWithBomAndLeavesStreamOpen(string encodingName)
    {
        const string content = """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(('Author''s Türkçe model'),'2;1');
            FILE_NAME('Part.step','2026-07-14T22:00:00',('MPC'),('Org'),'Writer','System','Auth');
            FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));
            ENDSEC;
            DATA;
            ENDSEC;
            END-ISO-10303-21;
            """;
        Encoding encoding = Encoding.GetEncoding(encodingName);
        byte[] bytes = encoding.GetPreamble().Concat(encoding.GetBytes(content)).ToArray();
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".step");
        try
        {
            File.WriteAllBytes(path, bytes);
            var reader = new StepHeaderReader();
            var expected = reader.Read(path);
            // Consume from the current position, even with an unrelated prefix.
            byte[] prefixed = new byte[] { 1, 2, 3 }.Concat(bytes).ToArray();
            using var capture = new MemoryStream(prefixed, writable: false);
            capture.Position = 3;
            // Replacing the path must not change captured header metadata.
            File.WriteAllText(path, "not a STEP document");
            var actual = reader.ReadCaptured(capture);
            Assert.True(capture.CanRead);
            Assert.Equal(capture.Length, capture.Position);
            Assert.Equal(CadConnectorResultStatus.Succeeded, expected.Status);
            Assert.Equal(expected.Status, actual.Status);
            Assert.Empty(actual.Diagnostics);
            var a = expected.Value!;
            var b = actual.Value!;
            Assert.Equal(a.Descriptions.ToArray(), b.Descriptions.ToArray());
            Assert.Equal(a.Schemas.ToArray(), b.Schemas.ToArray());
            Assert.Equal((a.ImplementationLevel, a.FileName, a.TimeStamp, a.Author,
                a.Organization, a.PreprocessorVersion, a.OriginatingSystem, a.Authorization),
                (b.ImplementationLevel, b.FileName, b.TimeStamp, b.Author,
                b.Organization, b.PreprocessorVersion, b.OriginatingSystem, b.Authorization));
            Assert.Equal("Author's Türkçe model", b.Descriptions[0]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ReadCaptured_MissingHeaderKeepsExistingDiagnostic()
    {
        const string content = "ISO-10303-21; DATA; ENDSEC; END-ISO-10303-21;";
        var reader = new StepHeaderReader();
        using var capture = new MemoryStream(Encoding.UTF8.GetBytes(content), writable: false);
        var actual = reader.ReadCaptured(capture);
        Assert.Equal(CadConnectorResultStatus.Failed, actual.Status);
        Assert.Null(actual.Value);
        Assert.Equal("STEP_HEADER_NOT_FOUND", Assert.Single(actual.Diagnostics).Code);
        Assert.True(capture.CanRead);
    }

    [Fact]
    public void ReadCaptured_StreamFailurePropagatesWithoutDisposal()
    {
        var original = new IOException("capture infrastructure failure");
        using var capture = new FailingReadStream(original);
        Assert.Same(original, Assert.Throws<IOException>(() => new StepHeaderReader().ReadCaptured(capture)));
        Assert.True(capture.CanRead);
    }

    private sealed class FailingReadStream(Exception failure) : Stream
    {
        private bool _disposed;
        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw failure;
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }
    }

    private static string CreateTemporaryStepFile(
        string content)
    {
        var filePath =
            Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid():N}.step");

        File.WriteAllText(
            filePath,
            content);

        return filePath;
    }
}