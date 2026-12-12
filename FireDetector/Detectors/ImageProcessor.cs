using SkiaSharp;
using System.Reflection;
using static System.Net.Mime.MediaTypeNames;

namespace FireDetector.Detectors
{

    public static class ImageProcessor
    {
        private static readonly SKTypeface _face;
        static ImageProcessor()
        {
            _face = LoadFontFromResource("simhei");
        }

        #region 字体相关

        private static SKTypeface LoadFontFromResource(string fontName)
        {
            var (stream, type) = GetFontStreamFromResource(fontName);
            if (stream != null)
            {
                try
                {
                    if (type == "t")
                        return SKTypeface.FromStream(stream);
                    else if (type == "c")
                        return SKTypeface.FromStream(stream);
                }
                finally
                {
                    stream.Dispose();
                }
            }

            return SKTypeface.Default;
        }

        private static (Stream stream, string type) GetFontStreamFromResource(string fontName)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var mns = asm.GetManifestResourceNames().Where(p => p.EndsWith($"{fontName}.ttf") || p.EndsWith($"{fontName}.ttc"));
                if (mns.Any())
                {
                    var fnm = mns.First();
                    var stm = asm.GetManifestResourceStream(fnm);
                    if (stm != null)
                        return (stm, fnm.EndsWith(".ttc") ? "c" : "t");
                    else
                        return default;
                }
                else
                    return default;
            }
            catch (Exception)
            {
                return default;
            }
        }
        #endregion


        /// <summary>
        /// 实现 Letterbox 预处理
        /// </summary>
        public static (SKBitmap letterboxedImage, float scale, int padLeft, int padTop) Letterbox(SKBitmap image, int targetSize)
        {
            float originalWidth = image.Width;
            float originalHeight = image.Height;

            // 计算缩放比例，取长宽缩放较小的那个
            float scale = Math.Min(targetSize / originalWidth, targetSize / originalHeight);

            int newWidth = (int)Math.Round(originalWidth * scale);
            int newHeight = (int)Math.Round(originalHeight * scale);

            // 计算填充的边距
            int padLeft = (targetSize - newWidth) / 2;
            int padTop = (targetSize - newHeight) / 2;

            // 创建目标大小的画布，填充灰色(114,114,114)
            var letterboxed = new SKBitmap(targetSize, targetSize);
            using var canvas = new SKCanvas(letterboxed);
            canvas.Clear(new SKColor(114, 114, 114));

            // 将原始图像缩放到新尺寸并画在居中位置
            //using var resized = image.Resize(new SKImageInfo(newWidth, newHeight), SKFilterQuality.High);
            using var resized = image.Resize(new SKImageInfo(newWidth, newHeight), SKSamplingOptions.Default);
            if (resized != null)
            {
                canvas.DrawBitmap(resized, padLeft, padTop);
            }

            return (letterboxed, scale, padLeft, padTop);
        }

        /// <summary>
        /// 将缩放后图像的坐标映射回原图
        /// </summary>
        public static SKRectI ScaleBoxToOriginal(SKRectI box, float scale, int padLeft, int padTop)
        {
            // 1. 减去填充的偏移量
            float x1 = box.Left - padLeft;
            float y1 = box.Top - padTop;
            float x2 = box.Right - padLeft;
            float y2 = box.Bottom - padTop;

            // 2. 除以缩放比例还原
            x1 /= scale;
            y1 /= scale;
            x2 /= scale;
            y2 /= scale;

            // 3. 限制在合理范围内，防止越界
            x1 = Math.Max(0, x1);
            y1 = Math.Max(0, y1);
            x2 = Math.Max(0, x2);
            y2 = Math.Max(0, y2);

            return new SKRectI((int)x1, (int)y1, (int)x2, (int)y2);
        }
        /// <summary>
        /// 根据检测结果在原图上绘制识别框和置信度标签
        /// </summary>
        /// <param name="originalImage">原始输入的 SKBitmap</param>
        /// <param name="outcome">YOLO 检测结果</param>
        /// <returns>带有绘制框的新位图（不修改原图）</returns>
        public static SKBitmap DrawDetections(SKBitmap originalImage, DetectionResult outcome)
        {
            // 创建一个副本，避免修改原图
            var resultBitmap = new SKBitmap(originalImage.Width, originalImage.Height);
            using (var canvas = new SKCanvas(resultBitmap))
            {
                canvas.DrawBitmap(originalImage, 0, 0);

                // 定义画笔
                using var boxPaint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 3,
                    IsAntialias = true
                };

                using var textPaint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };

                using var textFont = new SKFont(_face, 20);

                using var bgPaint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };

                foreach (var item in outcome.Items)
                {
                    // 用不同颜色区分标签：fire为红色，smoke为橙色，其他为绿色
                    SKColor color = item.Label.ToLower() switch
                    {
                        "火" => SKColors.Red,
                        "烟" => SKColors.Orange,
                        "人" => SKColors.Blue,
                        _ => SKColors.Green
                    };

                    boxPaint.Color = color;
                    textPaint.Color = SKColors.White;
                    bgPaint.Color = color;

                    // 绘制矩形框
                    var rect = new SKRect(item.Left, item.Top, item.Right, item.Bottom);
                    canvas.DrawRect(rect, boxPaint);

                    // 准备标签文本
                    string labelText = $"{item.Label} {item.Confidence:P0}"; // e.g. "fire 92%"

                    // 测量文本宽度，绘制背景色块
                    //float textWidth = textPaint.MeasureText(labelText);
                    //float textHeight = textPaint.FontMetrics.Bottom - textPaint.FontMetrics.Top;
                    float textWidth = textFont.MeasureText(labelText, textPaint);

                    var textHeight = textFont.GetFontMetrics(out _);
                    //float textHeight = mct;// mc.Bottom - mc.Top;
                    var tp = Math.Max(0, rect.Top - textHeight - 4);
                    var tb = tp + textHeight + 3;
                    // 标签背景框画在检测框上方
                    var bgRect = new SKRect(
                        rect.Left - 1,
                        tp,//rect.Top - textHeight - 4,
                        rect.Left + textWidth + 8,
                        tb//rect.Top
                    );
                    canvas.DrawRect(bgRect, bgPaint);

                    // 绘制标签文本
                    canvas.DrawText(
                        labelText,
                        rect.Left + 4,
                        tp + textHeight - 4, //rect.Top - 4,
                        SKTextAlign.Left,
                        textFont,
                        textPaint
                    );
                }
            }
            return resultBitmap;
        }
        public static void Save(this SKBitmap image, Stream stream, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg, int quality = 100)
        {
            using SKData sKData = image.Encode(format, quality);
            sKData.SaveTo(stream);
        }
        public static void Save(this SKImage image, Stream stream, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg, int quality = 100)
        {
            using SKData sKData = image.Encode(format, quality);
            sKData.SaveTo(stream);
        }
    }
}
