using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class AutoUpdateServiceTests
    {
        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public List<string> RequestedUrls { get; } = new List<string>();

            public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestedUrls.Add(request.RequestUri!.ToString());
                return Task.FromResult(_responder(request));
            }
        }

        private static AutoUpdateService CreateService(
            FakeHandler handler, bool enabled = true)
        {
            var options = Options.Create(new UpdateOptions
            {
                Enabled = enabled,
                Repository = "MMNext-Org/MMNext-POS"
            });
            return new AutoUpdateService(options, new HttpClient(handler));
        }

        private static string ReleaseJson(string tag, string body, params string[] assetNames)
        {
            var assets = new StringBuilder();
            foreach (var name in assetNames)
            {
                if (assets.Length > 0)
                {
                    assets.Append(',');
                }

                assets.Append("{\"name\":\"").Append(name)
                    .Append("\",\"browser_download_url\":\"https://example.test/")
                    .Append(name).Append("\",\"size\":10485760}");
            }

            return "{\"tag_name\":\"" + tag + "\",\"body\":\"" + body
                + "\",\"html_url\":\"https://github.com/MMNext-Org/MMNext-POS/releases/tag/"
                + tag + "\",\"assets\":[" + assets + "]}";
        }

        private static HttpResponseMessage Json(string json)
            => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        [Theory]
        [InlineData("1.3.0", "1.2.9", true)]
        [InlineData("v2.0.0", "1.9.9", true)]
        [InlineData("1.2.3", "1.2.3", false)]
        [InlineData("1.2.2", "1.2.3", false)]
        [InlineData("1.2.3", "1.2.3-beta.1", true)]
        [InlineData("1.2.3-beta.2", "1.2.3-beta.1", true)]
        [InlineData("not-a-version", "1.0.0", false)]
        public void IsNewerVersion_ComparesSemVer(string candidate, string current, bool expected)
        {
            Assert.Equal(expected, AutoUpdateService.IsNewerVersion(candidate, current));
        }

        [Fact]
        public async Task Check_NewerRelease_PicksWinX64ZipAndChecksumFromNotes()
        {
            var zipBytes = Encoding.UTF8.GetBytes("fake-zip");
            var sha = Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();
            var handler = new FakeHandler(_ => Json(ReleaseJson(
                "v1.3.0",
                "Changes here.\\n" + sha + "  MMNextPOS-win-x64.zip",
                "MMNextPOS-linux.zip", "MMNextPOS-win-x64.zip")));

            var result = await CreateService(handler).CheckForUpdateAsync("1.2.0");

            Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
            Assert.Equal("1.3.0", result.LatestVersion);
            Assert.Equal("MMNextPOS-win-x64.zip", result.AssetName);
            Assert.Equal(sha, result.ExpectedSha256);
            Assert.Contains("api.github.com/repos/MMNext-Org/MMNext-POS/releases/latest",
                handler.RequestedUrls[0]);
        }

        [Fact]
        public async Task Check_SameVersion_IsUpToDate()
        {
            var handler = new FakeHandler(_ => Json(ReleaseJson(
                "v1.2.0", "", "MMNextPOS-win-x64.zip")));

            var result = await CreateService(handler).CheckForUpdateAsync("1.2.0");

            Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        }

        [Fact]
        public async Task Check_GitHubError_ReturnsCheckFailedWithoutThrowing()
        {
            var handler = new FakeHandler(_ =>
                new HttpResponseMessage(HttpStatusCode.NotFound));

            var result = await CreateService(handler).CheckForUpdateAsync("1.2.0");

            Assert.Equal(UpdateCheckStatus.CheckFailed, result.Status);
            Assert.Contains("404", result.Error);
        }

        [Fact]
        public async Task Check_Disabled_MakesNoRequest()
        {
            var handler = new FakeHandler(_ => Json("{}"));

            var result = await CreateService(handler, enabled: false)
                .CheckForUpdateAsync("1.2.0");

            Assert.Equal(UpdateCheckStatus.Disabled, result.Status);
            Assert.Empty(handler.RequestedUrls);
        }

        [Fact]
        public async Task Download_VerifiesChecksumAndReturnsPathWithoutInstalling()
        {
            var zipBytes = Encoding.UTF8.GetBytes("fake-zip-bytes");
            var sha = Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();
            var handler = new FakeHandler(request =>
                request.RequestUri!.ToString().Contains("api.github.com")
                    ? Json(ReleaseJson("v1.3.0",
                        sha + "  MMNextPOS-win-x64.zip", "MMNextPOS-win-x64.zip"))
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(zipBytes)
                    });
            var service = CreateService(handler);
            var update = await service.CheckForUpdateAsync("1.2.0");
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

            try
            {
                var path = await service.DownloadAndVerifyAsync(update, dir);

                Assert.Equal(Path.Combine(dir, "MMNextPOS-win-x64.zip"), path);
                Assert.Equal(zipBytes, await File.ReadAllBytesAsync(path));
                Assert.Contains("Nothing will be installed automatically",
                    service.BuildPromptMessage(update));
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
        }

        [Fact]
        public async Task Download_ChecksumMismatch_DeletesFileAndThrows()
        {
            var handler = new FakeHandler(request =>
                request.RequestUri!.ToString().Contains("api.github.com")
                    ? Json(ReleaseJson("v1.3.0",
                        new string('a', 64) + "  MMNextPOS-win-x64.zip",
                        "MMNextPOS-win-x64.zip"))
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(Encoding.UTF8.GetBytes("tampered"))
                    });
            var service = CreateService(handler);
            var update = await service.CheckForUpdateAsync("1.2.0");
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

            try
            {
                await Assert.ThrowsAsync<InvalidDataException>(
                    () => service.DownloadAndVerifyAsync(update, dir));
                Assert.False(File.Exists(Path.Combine(dir, "MMNextPOS-win-x64.zip")));
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
        }
    }
}
