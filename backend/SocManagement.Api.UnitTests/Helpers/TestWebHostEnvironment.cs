using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace SocManagement.Api.UnitTests.Helpers;

public sealed class TestWebHostEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "SocManagement.Api";
    public string EnvironmentName { get; set; } = "Testing";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public string WebRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
}
