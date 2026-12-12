using FireDetector.Detectors;
using FireDetectService.Services;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using SkiaSharp;
using System.Collections.Concurrent;
using System.Net;
using YoloDotNet;
using YoloDotNet.Enums;
using YoloDotNet.ExecutionProvider.Cpu;
using YoloDotNet.Extensions;
using YoloDotNet.Models;

namespace FireDetectService
{
    public class Program
    {
        public static void Main(string[] args)
        {

            WebApplicationOptions opts;
            var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");

            if (Directory.Exists(wwwroot))
            {
                opts = new WebApplicationOptions() { Args = args, WebRootPath = wwwroot };
            }
            else
                opts = new WebApplicationOptions() { Args = args };

            var builder = WebApplication.CreateBuilder(opts);

            // Add services to the container.
            builder.Services.AddControllers();
            // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();
            // 限制上传文件大小为 20 MB.
            builder.Services.Configure<FormOptions>
                (o => o.MultipartBodyLengthLimit = 20 * 1024 * 1024);
            // 注册推理服务：全局单例，模型只加载一次
            builder.Services.AddSingleton<YoloDetector>();
            // 预加载模型
            builder.Services.AddHostedService<YoloWarmUpHostedService>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }
            app.MapControllers();
            app.UseStaticFiles();
            app.MapFallbackToFile("/", "/index.html");
            RegistStart(app);
            app.Run();
        }

        private static void RegistStart(WebApplication app)
        {
            // 获取生命周期服务，在应用完全启动后打开浏览器
            var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
            lifetime.ApplicationStarted.Register(() =>
            {

                // 仅 Windows 平台执行
                if (OperatingSystem.IsWindows())
                {
                    var server = app.Services.GetRequiredService<IServer>();
                    var addressesFeature = server.Features.Get<IServerAddressesFeature>();
                    var address = addressesFeature?.Addresses.FirstOrDefault();
                    if (address != null && Uri.TryCreate(address, UriKind.Absolute, out var uri))
                    {
                        // 将通配符 * 或 + 替换为 localhost，便于浏览器访问
                        var host = uri.Host is "*" or "+" or "[::]" ? "localhost" : uri.Host;
                        var url = $"http://{host}:{uri.Port}";

                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "cmd",
                            Arguments = $"/c start {url}",
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                    }
                }
            });

        }
    }
}
