using System;
using System.Collections.Generic;

namespace VTEHub
{
    // Pure C# float32 forward engine for the Stage-3/4 model_export.json MLPs.
    // No third-party dependency: data structures are filled by NeuralNetModelLoader
    // and consumed by NeuralNetStrategy.  Matrix convention is row-major
    // weights[in * outFeatures + out], matching the Python export.
    public sealed class NeuralLayer
    {
        public int InFeatures;
        public int OutFeatures;
        public float[] Weights;
        public float[] Bias;
        public string Activation;
    }

    public sealed class NeuralPortfolioSettings
    {
        public int TopK = 2;
        public float TargetWeight = 0.40f;
        public float ScoreThreshold = 0.50f;
        public float Deadzone = 0.05f;
    }

    public sealed class NeuralModel
    {
        public string ModelId;
        public string FeatureConfigHash;
        public string[] FeatureNames;
        public float[] Mean;
        public float[] Std;
        public bool[] ZeroChannels;
        public List<NeuralLayer> Layers = new List<NeuralLayer>();
        public NeuralPortfolioSettings Portfolio = new NeuralPortfolioSettings();
        // Reused per-model buffers; settlement runs on the main thread only.
        private float[] bufferA;
        private float[] bufferB;

        public float Score(double[] rawFeatures)
        {
            if (rawFeatures == null || rawFeatures.Length != FeatureNames.Length)
                throw new ArgumentException("Feature vector width mismatch");
            EnsureBuffers();
            float[] a = bufferA;
            float[] b = bufferB;
            for (int i = 0; i < rawFeatures.Length; i++)
            {
                double raw = rawFeatures[i];
                float value = ZeroChannels[i] ? 0f : (double.IsNaN(raw) || double.IsInfinity(raw) ? 0f : (float)raw);
                a[i] = (value - Mean[i]) / Std[i];
            }
            for (int layerIndex = 0; layerIndex < Layers.Count; layerIndex++)
            {
                NeuralLayer layer = Layers[layerIndex];
                for (int j = 0; j < layer.OutFeatures; j++)
                {
                    float sum = layer.Bias[j];
                    int offset = j;
                    for (int i = 0; i < layer.InFeatures; i++, offset += layer.OutFeatures)
                        sum += a[i] * layer.Weights[offset];
                    b[j] = NeuralNetForwardEngine.Activate(layer.Activation, sum);
                }
                float[] swap = a;
                a = b;
                b = swap;
            }
            return a[0];
        }

        private void EnsureBuffers()
        {
            int size = FeatureNames.Length;
            for (int i = 0; i < Layers.Count; i++)
                if (Layers[i].OutFeatures > size) size = Layers[i].OutFeatures;
            if (bufferA == null || bufferA.Length < size)
            {
                bufferA = new float[size];
                bufferB = new float[size];
            }
        }
    }

    public static class NeuralNetForwardEngine
    {
        public static float Activate(string activation, float value)
        {
            switch (activation)
            {
                case "tanh": return (float)Math.Tanh(value);
                case "relu": return value > 0f ? value : 0f;
                case "sigmoid":
                    if (value < -40f) value = -40f;
                    else if (value > 40f) value = 40f;
                    return 1f / (1f + (float)Math.Exp(-value));
                case "linear": return value;
                default: throw new ArgumentException("Unsupported activation: " + activation);
            }
        }

        // Convenience entry point for parity tests and callers that do not need
        // the per-model buffer reuse.
        public static float Forward(NeuralModel model, double[] rawFeatures)
        {
            if (model == null) throw new ArgumentNullException("model");
            return model.Score(rawFeatures);
        }
    }
}
