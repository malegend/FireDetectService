using FireDetector.Detectors;
using FireDetector.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FireDetectService.Controllers
{
    [ApiController]
    [Route("/api/detect")]
    public class FireDetectController(YoloDetector detector, ILogger<FireDetectController> logger) : ControllerBase
    {

        private readonly YoloDetector _detector = detector;
        private readonly ILogger<FireDetectController> _logger = logger;

        [HttpPost(), Route("/api/detect/fire"), AllowAnonymous, IgnoreAntiforgeryToken]
        public async Task<ActionResult> DetectFire([FromForm] IFormFile? file, [FromForm] string? base64, bool? withimg)
        {
            if (base64 != null)
            {
                var buff = new byte[base64.Length];
                if (!Convert.TryFromBase64String(base64, buff, out var written))
                {
                    return "解析 base64 格式图片失败。".Failure<DetectionResult>().ToJsonResult();
                }
                using var stm = new MemoryStream(buff, 0, written);
                return _detector.DetectSmokeOrFire(stm, withimg ?? false).ToJsonResult();
            }
            else if (file != null)
            {
                using var stm = new MemoryStream((int)file.Length);
                await file.CopyToAsync(stm);
                stm.Seek(0, SeekOrigin.Begin);
                return _detector.DetectSmokeOrFire(stm, withimg ?? false).ToJsonResult();
            }
            else
                return "没有上传图片文件。".Failure<DetectionResult>().ToJsonResult();
        }
        [HttpPost(), Route("/api/detect/fireimg"), AllowAnonymous, IgnoreAntiforgeryToken]
        public async Task<ActionResult> DetectFire([FromForm] IFormFile? file, [FromForm] string? base64)
        {
            QueryResult<DetectionResult> ret;
            if (base64 != null)
            {
                var buff = new byte[base64.Length];
                if (!Convert.TryFromBase64String(base64, buff, out var written))
                {
                    return "解析 base64 格式图片失败。".Failure<DetectionResult>().ToJsonResult();
                }
                using var stm = new MemoryStream(buff, 0, written);
                ret = _detector.DetectSmokeOrFire(stm, true);
            }
            else if (file != null)
            {
                using var stm = new MemoryStream((int)file.Length);
                await file.CopyToAsync(stm);
                stm.Seek(0, SeekOrigin.Begin);
                ret = _detector.DetectSmokeOrFire(stm, true);
            }
            else
                return "没有上传图片文件。".Failure<DetectionResult>().ToJsonResult();

            if(ret.Value?.Image==null)
                return "识别失败。".Failure<DetectionResult>().ToJsonResult();
            var stream = new MemoryStream(ret.Value.Image);
            return new FileStreamResult(stream, "image/png");
        }
    }
}
