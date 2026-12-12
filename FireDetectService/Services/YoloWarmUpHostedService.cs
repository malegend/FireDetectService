using FireDetector.Detectors;
using SkiaSharp;

namespace FireDetectService.Services
{

    // 启动预热：第一次推理要初始化 ONNX Runtime，预热后首个用户请求就不会超时
    public class YoloWarmUpHostedService(YoloDetector detector) : IHostedService
    {
        private readonly YoloDetector _detector = detector;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            using var dummy = new SKBitmap(640, 640);
            _detector.DetectSmokeOrFire(dummy);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
