using FireDetector.Utils;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using System.Reflection.Emit;
using YoloDotNet;
using YoloDotNet.Enums;
using YoloDotNet.ExecutionProvider.Cpu;
using YoloDotNet.ExecutionProvider.Cuda;
using YoloDotNet.Extensions;
using YoloDotNet.Models;
using YoloDotNet.Models.Interfaces;

namespace FireDetector.Detectors
{

    // ======================= 推理服务 =======================
    public sealed class YoloDetector : IDisposable
    {
        private readonly Yolo _yolo;
        private readonly ILogger<YoloDetector> _logger;
        private readonly SemaphoreSlim _lock = new(1, 1);

        /// <summary>
        /// 判断是否命中火焰/烟雾目标的集合
        /// </summary>
        private static readonly HashSet<string> FireSmokeKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "fire", "火", "flame", "smoke", "烟", "fire_smoke", "smoke_fire", "烟火"
        };

        /// <summary>
        /// 模型里类别名及中文名称
        /// </summary>
        private static readonly Dictionary<string, string> TargetLabels = new(StringComparer.OrdinalIgnoreCase)
            {
                { "fire","火" }, { "火", "火" }, { "flame", "火" },
                { "smoke", "烟" }, { "烟", "烟" },
                { "fire_smoke", "烟火" }, { "smoke_fire", "烟火" }, { "烟火", "烟火" },
                { "person", "人" }, { "bicycle", "自行车" }, { "car", "汽车" }, { "motorcycle", "摩托车" },
                { "airplane", "飞机" }, { "bus", "公交车" }, { "train", "火车" }, { "truck", "卡车" },
                { "boat", "船" }, { "traffic light", "红绿灯" }, { "fire hydrant", "消防栓" }, { "stop sign", "停止标志" },
                { "parking meter", "停车计时器" }, { "bench", "长椅" }, { "bird", "鸟" }, { "cat", "猫" },
                { "dog", "狗" }, { "horse", "马" }, { "sheep", "羊" }, { "cow", "牛" },
                { "elephant", "大象" }, { "bear", "熊" }, { "zebra", "斑马" }, { "giraffe", "长颈鹿" },
                { "backpack", "背包" }, { "umbrella", "雨伞" }, { "handbag", "手提包" }, { "tie", "领带" },
                { "suitcase", "行李箱" }, { "frisbee", "飞盘" }, { "skis", "滑雪板" }, { "snowboard", "单板滑雪板" },
                { "sports ball", "运动球" }, { "kite", "风筝" }, { "baseball bat", "棒球棒" }, { "baseball glove", "棒球手套" },
                { "skateboard", "滑板" }, { "surfboard", "冲浪板" }, { "tennis racket", "网球拍" }, { "bottle", "瓶子" },
                { "wine glass", "酒杯" }, { "cup", "杯子" }, { "fork", "叉子" }, { "knife", "刀" },
                { "spoon", "勺子" }, { "bowl", "碗" }, { "banana", "香蕉" }, { "apple", "苹果" },
                { "sandwich", "三明治" }, { "orange", "橙子" }, { "broccoli", "西兰花" }, { "carrot", "胡萝卜" },
                { "hot dog", "热狗" }, { "pizza", "披萨" }, { "donut", "甜甜圈" }, { "cake", "蛋糕" },
                { "chair", "椅子" }, { "couch", "沙发" }, { "potted plant", "盆栽" }, { "bed", "床" },
                { "dining table", "餐桌" }, { "toilet", "马桶" }, { "tv", "电视" }, { "laptop", "笔记本电脑" },
                { "mouse", "鼠标" }, { "remote", "遥控器" }, { "keyboard", "键盘" }, { "cell phone", "手机" },
                { "microwave", "微波炉" }, { "oven", "烤箱" }, { "toaster", "烤面包机" }, { "sink", "水槽" },
                { "refrigerator", "冰箱" }, { "book", "书" }, { "clock", "时钟" }, { "vase", "花瓶" },
                { "scissors", "剪刀" }, { "teddy bear", "泰迪熊" }, { "hair drier", "吹风机" }, { "toothbrush", "牙刷" }
            };

        // 置信度 / IoU 阈值（建议通过 appsettings 配置）
        /// <summary>
        /// 置信度
        /// </summary>
        private readonly float _confidence;
        /// <summary>
        /// IoU 阈值
        /// </summary>
        private readonly float _iou;

        private readonly int _letterboxSize;
        public YoloDetector(IConfiguration config, ILogger<YoloDetector> logger)
        {
            _logger = logger;
            var modelPath = config["Yolo:ModelPath"] ?? "models/yolov11s/best.onnx";
            _confidence = config.GetValue("Yolo:Confidence", 0.25f);
            _iou = config.GetValue("Yolo:IoU", 0.45f);
            _letterboxSize = config.GetValue("Yolo:LetterboxSize", 640);
            var prov = config.GetValue("Yolo:Provider", "CPU");

            modelPath = Path.Combine(AppContext.BaseDirectory, modelPath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(modelPath))
                throw new FileNotFoundException($"未找到模型文件：{Path.GetFullPath(modelPath)}");

            // v4.x：核心库 + 独立执行提供程序，CPU、CUDA(英伟达)，GPU 默认为 CUDA。
            IExecutionProvider provider =
                "CPU".EqualsIgnoreCase(prov) ? new CpuExecutionProvider(modelPath) :
                "CUDA".EqualsIgnoreCase(prov) || "CPU".EqualsIgnoreCase(prov) ? new CudaExecutionProvider(modelPath) :
                 new CpuExecutionProvider(modelPath);

            _yolo = new Yolo(new YoloOptions
            {
                ExecutionProvider = provider,
                ImageResize = ImageResize.Proportional  // 与 Ultralytics 默认 letterbox 一致
            });

            _logger.LogInformation("YOLO 模型已加载：{Model}，类型 {Type}", modelPath, _yolo.OnnxModel.ModelType);
        }

        public QueryResult<DetectionResult> DetectSmokeOrFire(Stream image, bool isExportImage = false)
        {
            using var bitmap = SKBitmap.Decode(image);
            if (bitmap is null)
            {
                return QueryResult.Failure<DetectionResult>("无法解码图片，请检查文件格式。");
            }
            try
            {
                return DetectSmokeOrFire(bitmap, isExportImage);
            }
            catch (Exception ex)
            {
                return ex.Failure<DetectionResult>();
            }
        }

        public QueryResult<DetectionResult> DetectSmokeOrFire(SKBitmap image, bool isExportImage = false)
        {
            IList<ObjectDetection> results;

            // ONNX Runtime 的 InferenceSession 并非完全线程安全，并发请求时排队执行
            _lock.Wait();
            try
            {
                results = _yolo.RunObjectDetection(image, confidence: _confidence, iou: _iou);
            }
            finally
            {
                _lock.Release();
            }

            var items = MergeFireOrSmokeObjects(results)
                .Select(r => new DetectionItem(TargetLabels.TryGetValue(r.Label.Name, out string? name) ? name : r.Label.Name, r.Confidence, r.BoundingBox))
                .ToList();

            var smokeOrFire = items.Where(i => FireSmokeKeys.Contains(i.Label)).ToList();
            var max = smokeOrFire.Count > 0 ? smokeOrFire.Max(i => i.Confidence) : 0f;

            string level =
                max >= 0.75f ? "high" :
                max >= 0.50f ? "medium" :
                max > 0f ? "low" : "none";

            var ret = new DetectionResult(smokeOrFire.Count > 0, level, max, items);
            if (isExportImage)
            {
                using var img = ImageProcessor.DrawDetections(image, ret);
                using var stm = new MemoryStream(img.RowBytes);
                img.Save(stm, SKEncodedImageFormat.Png, 60);
                ret.Image = stm.ToArray();
            }
            return ret;
        }

        #region 合并烟火目标
        /// <summary>
        /// 合并烟火目标
        /// </summary>
        /// <param name="objs"></param>
        /// <returns></returns>
        private static List<ObjectDetection> MergeFireOrSmokeObjects(IList<ObjectDetection> objs)
        {
            // 1. 提取所有烟、火、烟火目标，以及非烟火目标
            var fireSmokeObjs = objs.Where(p => FireSmokeKeys.Contains(p.Label.Name)).ToList();
            var otherObjs = objs.Where(p => !FireSmokeKeys.Contains(p.Label.Name)).ToList();

            // 2. 按类别拆分（使用 StringComparer.OrdinalIgnoreCase 统一处理大小写）
            var fires = fireSmokeObjs.Where(p => p.Label.Name.Equals("fire", StringComparison.OrdinalIgnoreCase)
                                               || p.Label.Name.Equals("火")).ToList();
            var smokes = fireSmokeObjs.Where(p => p.Label.Name.Equals("smoke", StringComparison.OrdinalIgnoreCase)
                                                || p.Label.Name.Equals("烟")).ToList();
            var fireSmokes = fireSmokeObjs.Where(p => p.Label.Name.Equals("fire_smoke", StringComparison.OrdinalIgnoreCase)
                                                   || p.Label.Name.Equals("smoke_fire", StringComparison.OrdinalIgnoreCase)
                                                   || p.Label.Name.Equals("烟火")).ToList();

            // 3. 分别合并，并赋予新的标准标签
            var mergedFires = MergeOverlappingBoxes(fires, "fire");
            var mergedSmokes = MergeOverlappingBoxes(smokes, "smoke");
            var mergedFireSmokes = MergeOverlappingBoxes(fireSmokes, "fire_smoke");

            // 4. 组合最终结果：其他类 + 合并后的火/烟/烟火
            var result = new List<ObjectDetection>(otherObjs);
            result.AddRange(mergedFires);
            result.AddRange(mergedSmokes);
            result.AddRange(mergedFireSmokes);

            return result;
        }


        /// <summary>
        /// 合并集合内所有重叠的目标，并赋予新的标签。
        /// 使用“交集占较小框面积的比例”(IOI) 判断重叠，更适合合并部分重叠的碎片。
        /// </summary>
        /// <param name="objs">待合并的目标集合</param>
        /// <param name="newLabel">合并后赋予的标签名</param>
        /// <param name="overlapThreshold">重叠比例阈值，默认 0.3（30%）</param>
        /// <returns>合并后的目标集合</returns>
        private static IEnumerable<ObjectDetection> MergeOverlappingBoxes(
            IEnumerable<ObjectDetection> objs,
            string newLabel,
            float overlapThreshold = 0.3f)
        {
            var list = objs.ToList();
            if (list.Count == 0) return list;

            // 按置信度降序排序，优先保留高置信度的框
            var sorted = list.OrderByDescending(o => o.Confidence).ToList();
            var merged = new List<ObjectDetection>();

            foreach (var current in sorted)
            {
                bool hasMerged = false;

                for (int i = 0; i < merged.Count; i++)
                {
                    if (IsOverlapping(merged[i].BoundingBox, current.BoundingBox, overlapThreshold))
                    {
                        // 合并：取并集（最小外接矩形），置信度取最大值
                        var unionBox = Union(merged[i].BoundingBox, current.BoundingBox);
                        merged[i] = CreateDetection(unionBox, newLabel, Math.Max(merged[i].Confidence, current.Confidence));
                        hasMerged = true;
                        break; // 合并到第一个重叠的框后，跳出内层循环
                    }
                }

                if (!hasMerged)
                {
                    // 没有重叠，作为新框加入
                    merged.Add(CreateDetection(current.BoundingBox, newLabel, current.Confidence));
                }
            }

            // 由于合并过程中可能产生新的重叠，进行多轮收敛（可选，但更严谨）
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < merged.Count; i++)
                {
                    for (int j = i + 1; j < merged.Count; j++)
                    {
                        if (IsOverlapping(merged[i].BoundingBox, merged[j].BoundingBox, overlapThreshold))
                        {
                            var unionBox = Union(merged[i].BoundingBox, merged[j].BoundingBox);
                            merged[i] = CreateDetection(unionBox, newLabel, Math.Max(merged[i].Confidence, merged[j].Confidence));
                            merged.RemoveAt(j);
                            changed = true;
                            j--; // 重新检查当前索引
                        }
                    }
                }
            }

            return merged;
        }

        /// <summary>
        /// 判断两个矩形是否重叠（交集面积占较小框面积的比例 >= 阈值）
        /// </summary>
        private static bool IsOverlapping(SKRectI a, SKRectI b, float threshold)
        {
            var intersection = SKRectI.Intersect(a, b);
            if (intersection.Width <= 0 || intersection.Height <= 0) return false;

            float interArea = (float)intersection.Width * intersection.Height;
            float minArea = Math.Min((float)a.Width * a.Height, (float)b.Width * b.Height);

            return minArea > 0 && (interArea / minArea) >= threshold;
        }

        /// <summary>
        /// 计算两个矩形的并集（最小外接矩形）
        /// </summary>
        private static SKRectI Union(SKRectI a, SKRectI b)
        {
            return new SKRectI(
                Math.Min(a.Left, b.Left),
                Math.Min(a.Top, b.Top),
                Math.Max(a.Right, b.Right),
                Math.Max(a.Bottom, b.Bottom)
            );
        }

        /// <summary>
        /// 辅助方法：根据指定的框、标签和置信度创建一个新的 ObjectDetection
        /// </summary>
        private static ObjectDetection CreateDetection(SKRectI box, string labelName, double confidence)
        {
            // 注意：这里假设你的 Label 类型有一个公开的构造函数或工厂方法。
            // 请根据你的实际项目结构调整。
            var label = new LabelModel() { Name = labelName };
            return new ObjectDetection() { Label = label, Confidence = confidence, BoundingBox = box };
        }
        #endregion

        public void Dispose()
        {
            _lock.Dispose();
            _yolo.Dispose();
        }
    }

    public class DetectionItem(string label, double confidence, SKRectI box)
    {
        public string Label { get; init; } = label;
        public double Confidence { get; init; } = confidence;
        public int Left { get; set; } = box.Left;
        public int Top { get; set; } = box.Top;
        public int Right { get; set; } = box.Right;
        public int Bottom { get; set; } = box.Bottom;

        public int Width { get => Right - Left + 1; }
        public int Height { get => Bottom - Top + 1; }
    }

    public class DetectionResult(bool hasSmokeOrFire, string riskLevel, double maxConfidence, IReadOnlyList<DetectionItem> items)
    {
        public bool HasSmokeOrFire { get; init; } = hasSmokeOrFire;
        public string RiskLevel { get; init; } = riskLevel;
        public double MaxConfidence { get; init; } = maxConfidence;
        public IReadOnlyList<DetectionItem> Items { get; init; } = items;

        public byte[]? Image { get; set; }
    }
}
