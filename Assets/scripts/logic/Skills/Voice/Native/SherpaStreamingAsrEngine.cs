using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NarutoVR.SealCombat
{
    /// <summary>基于 sherpa-onnx 在线流式中文 Zipformer ASR 与模糊拼音匹配的口令识别引擎。</summary>
    public sealed class SherpaStreamingAsrEngine : IKeywordEngine
    {
        const string LibraryName = "sherpa-onnx-c-api";
        static readonly float[] WarmupZeros = new float[4800]; // 0.3s leading context so sample-0 transients aren't clipped.

        readonly List<IntPtr> strings = new();
        readonly FuzzyPinyinMatcher matcher;
        readonly IntPtr recognizer;
        IntPtr stream;
        bool disposed;
        int consumedLength;
        int pendingConsumeAdvance;
        bool pendingEndpointReset;
        string lastRawCjk = "";

        public string NativeVersion { get; }
        public FuzzyPinyinMatcher Matcher => matcher;
        public string LastHeardText => matcher.LastHeardText;
        public float LastMatchScore => matcher.LastMatchScore;

        public SherpaStreamingAsrEngine(string modelDirectory, string hotwordsPath, IEnumerable<string> phrases, int numThreads = 2)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory)) throw new ArgumentException("缺少离线语音模型目录", nameof(modelDirectory));
            if (string.IsNullOrWhiteSpace(hotwordsPath)) throw new ArgumentException("缺少热词文件路径", nameof(hotwordsPath));
            if (!File.Exists(hotwordsPath)) throw new FileNotFoundException("缺少热词文件", hotwordsPath);

            NativeVersion = ReadUtf8(Native.GetVersion());
            string manifestPath = Path.Combine(modelDirectory, "model-manifest.json");
            var manifest = UnityEngine.JsonUtility.FromJson<NativeVoiceModelFiles.Manifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
            NativeVoiceModelFiles.ValidateManifest(manifest);
            if (!manifest.IsStreamingAsr)
                throw new InvalidDataException("当前模型清单不是 streaming-asr 类型，无法启动流式 ASR 引擎");

            matcher = new FuzzyPinyinMatcher(Path.Combine(modelDirectory, manifest.charPinyin), phrases);

            try
            {
                var config = new OnlineRecognizerConfig
                {
                    feature = new FeatureConfig { sampleRate = 16000, featureDimension = 80 },
                    model = new OnlineModelConfig
                    {
                        transducer = new TransducerConfig
                        {
                            encoder = ModelFile(modelDirectory, manifest.encoder),
                            decoder = ModelFile(modelDirectory, manifest.decoder),
                            joiner = ModelFile(modelDirectory, manifest.joiner)
                        },
                        tokens = ModelFile(modelDirectory, manifest.tokens),
                        numThreads = numThreads,
                        provider = AllocateUtf8("cpu"),
                        modelingUnit = AllocateUtf8("cjkchar")
                    },
                    decodingMethod = AllocateUtf8("modified_beam_search"),
                    maxActivePaths = 6,
                    enableEndpoint = 1,
                    rule1MinTrailingSilence = 1.2f,
                    rule2MinTrailingSilence = 0.45f,
                    rule3MinUtteranceLength = 12f,
                    hotwordsFile = AllocateUtf8(hotwordsPath),
                    hotwordsScore = 1.5f
                };

                recognizer = Native.CreateRecognizer(ref config);
                if (recognizer == IntPtr.Zero)
                    throw new InvalidOperationException("无法根据随包模型创建 sherpa-onnx 流式 ASR 识别器");
                stream = Native.CreateStream(recognizer);
                if (stream == IntPtr.Zero)
                    throw new InvalidOperationException("无法创建 sherpa-onnx 流式 ASR 音频流");
                Native.AcceptWaveform(stream, 16000, WarmupZeros, WarmupZeros.Length);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void SetPriorityPhrases(IEnumerable<string> phrases) => matcher.SetPriorityPhrases(phrases);

        public bool IsReady
        {
            get
            {
                CheckDisposed();
                return Native.IsReady(recognizer, stream) != 0;
            }
        }

        public void Accept(float[] samples, int sampleRate, int count)
        {
            CheckDisposed();
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (count < 0 || count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (count == 0) return;
            Native.AcceptWaveform(stream, sampleRate, samples, count);
        }

        public string Decode()
        {
            CheckDisposed();
            Native.Decode(recognizer, stream);
            IntPtr pointer = Native.GetResult(recognizer, stream);
            string rawText = "";
            if (pointer != IntPtr.Zero)
            {
                try
                {
                    var result = Marshal.PtrToStructure<OnlineRecognizerResult>(pointer);
                    rawText = ReadUtf8(result.text);
                }
                finally
                {
                    Native.DestroyResult(pointer);
                }
            }

            bool isEndpoint = Native.IsEndpoint(recognizer, stream) != 0;
            string fullCjk = SkillPhrase.Normalize(rawText);
            if (fullCjk.Length < consumedLength)
                consumedLength = 0;

            lastRawCjk = fullCjk;
            string unconsumed = consumedLength > 0 ? fullCjk.Substring(consumedLength) : fullCjk;

            if (matcher.TryMatch(unconsumed, isEndpoint, out string matchedPhrase, out _, out int endIndex))
            {
                pendingConsumeAdvance = endIndex;
                pendingEndpointReset = isEndpoint && (consumedLength + endIndex >= fullCjk.Length);
                return matchedPhrase;
            }

            if (isEndpoint)
            {
                Native.ResetStream(recognizer, stream);
                consumedLength = 0;
                pendingConsumeAdvance = 0;
                pendingEndpointReset = false;
            }
            return "";
        }

        public void Reset()
        {
            CheckDisposed();
            if (pendingEndpointReset)
            {
                Native.ResetStream(recognizer, stream);
                consumedLength = 0;
            }
            else if (pendingConsumeAdvance > 0)
            {
                consumedLength = Math.Min(consumedLength + pendingConsumeAdvance, lastRawCjk.Length);
            }
            pendingConsumeAdvance = 0;
            pendingEndpointReset = false;
        }

        public void RestartStream()
        {
            CheckDisposed();
            IntPtr fresh = Native.CreateStream(recognizer);
            if (fresh == IntPtr.Zero) throw new InvalidOperationException("无法重建 sherpa-onnx 流式 ASR 音频流");
            if (stream != IntPtr.Zero) Native.DestroyStream(stream);
            stream = fresh;
            Native.AcceptWaveform(stream, 16000, WarmupZeros, WarmupZeros.Length);
            consumedLength = 0;
            pendingConsumeAdvance = 0;
            pendingEndpointReset = false;
            lastRawCjk = "";
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (stream != IntPtr.Zero) { Native.DestroyStream(stream); stream = IntPtr.Zero; }
            if (recognizer != IntPtr.Zero) Native.DestroyRecognizer(recognizer);
            for (int i = 0; i < strings.Count; i++) Marshal.FreeHGlobal(strings[i]);
            strings.Clear();
        }

        void CheckDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(SherpaStreamingAsrEngine));
        }

        IntPtr ModelFile(string directory, string name)
        {
            string path = Path.Combine(directory, name);
            if (!File.Exists(path)) throw new FileNotFoundException("缺少原生流式 ASR 模型文件", path);
            return AllocateUtf8(path);
        }

        IntPtr AllocateUtf8(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes((text ?? "") + "\0");
            IntPtr memory = Marshal.AllocHGlobal(bytes.Length);
            try { Marshal.Copy(bytes, 0, memory, bytes.Length); strings.Add(memory); return memory; }
            catch { Marshal.FreeHGlobal(memory); throw; }
        }

        static string ReadUtf8(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return "";
            int length = 0;
            while (length < 65536 && Marshal.ReadByte(pointer, length) != 0) length++;
            if (length == 65536) throw new InvalidOperationException("Native text exceeds the supported UTF-8 string length.");
            byte[] bytes = new byte[length];
            Marshal.Copy(pointer, bytes, 0, length);
            return new UTF8Encoding(false, true).GetString(bytes);
        }

        // Exact v2.0.1 C API ABI layout matching SherpaOnnxOnlineRecognizerConfig & SherpaOnnxOnlineRecognizerResult.
        [StructLayout(LayoutKind.Sequential)] struct FeatureConfig { public int sampleRate, featureDimension; }
        [StructLayout(LayoutKind.Sequential)] struct TransducerConfig { public IntPtr encoder, decoder, joiner; }
        [StructLayout(LayoutKind.Sequential)] struct ParaformerConfig { public IntPtr encoder, decoder; }
        [StructLayout(LayoutKind.Sequential)] struct OneModelConfig { public IntPtr model; }
        [StructLayout(LayoutKind.Sequential)] struct OnlineModelConfig
        {
            public TransducerConfig transducer;
            public ParaformerConfig paraformer;
            public OneModelConfig zipformer2Ctc;
            public IntPtr tokens;
            public int numThreads;
            public IntPtr provider;
            public int debug;
            public IntPtr modelType, modelingUnit, bpeVocabulary, tokensBuffer;
            public int tokensBufferSize;
            public OneModelConfig nemoCtc, toneCtc;
        }
        [StructLayout(LayoutKind.Sequential)] struct OnlineCtcFstDecoderConfig { public IntPtr graph; public int maxActive; }
        [StructLayout(LayoutKind.Sequential)] struct HomophoneReplacerConfig { public IntPtr dictDir, lexicon, ruleFsts; }
        [StructLayout(LayoutKind.Sequential)] struct OnlineRecognizerConfig
        {
            public FeatureConfig feature;
            public OnlineModelConfig model;
            public IntPtr decodingMethod;
            public int maxActivePaths, enableEndpoint;
            public float rule1MinTrailingSilence, rule2MinTrailingSilence, rule3MinUtteranceLength;
            public IntPtr hotwordsFile;
            public float hotwordsScore;
            public OnlineCtcFstDecoderConfig ctcFstDecoder;
            public IntPtr ruleFsts, ruleFars;
            public float blankPenalty;
            public IntPtr hotwordsBuf;
            public int hotwordsBufSize;
            public HomophoneReplacerConfig hr;
        }
        [StructLayout(LayoutKind.Sequential)] struct OnlineRecognizerResult
        {
            public IntPtr text, tokens, tokensArr, timestamps;
            public int count;
            public IntPtr json;
        }

        static class Native
        {
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxGetVersionStr", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr GetVersion();
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxCreateOnlineRecognizer", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr CreateRecognizer(ref OnlineRecognizerConfig config);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxDestroyOnlineRecognizer", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void DestroyRecognizer(IntPtr recognizer);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxCreateOnlineStream", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr CreateStream(IntPtr recognizer);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxDestroyOnlineStream", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void DestroyStream(IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxOnlineStreamAcceptWaveform", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void AcceptWaveform(IntPtr stream, int sampleRate, [In] float[] samples, int count);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxIsOnlineStreamReady", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int IsReady(IntPtr recognizer, IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxDecodeOnlineStream", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void Decode(IntPtr recognizer, IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxOnlineStreamReset", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void ResetStream(IntPtr recognizer, IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxOnlineStreamIsEndpoint", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int IsEndpoint(IntPtr recognizer, IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxGetOnlineStreamResult", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr GetResult(IntPtr recognizer, IntPtr stream);
            [DllImport(LibraryName, EntryPoint = "SherpaOnnxDestroyOnlineRecognizerResult", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void DestroyResult(IntPtr result);
        }
    }
}
