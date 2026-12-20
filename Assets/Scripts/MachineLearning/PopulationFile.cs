using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NeuralNet;
using UnityEngine;

/// <summary>
/// Saves and loads a trained population as JSON. The file lists the network's layers once, then the best fitness of
/// every generation so far, then every agent best first with its fitness and seed, and its neurons layer by layer,
/// one neuron per line:
/// <code>
/// {
///     "format": "perceptron-population",
///     "version": 1,
///     "trainer": "DroneAgentTrainer",
///     "savedAt": "2026-12-20T20:31:05",
///     "generation": 412,
///     "layers": [
///         { "neurons": 14, "activation": "Linear" },
///         { "neurons": 16, "activation": "Tanh" }
///     ],
///     "history": [
///         { "generation": 0, "course": "TrackOne", "bestFitness": 3.2 },
///         { "generation": 1, "course": "TrackOne", "bestFitness": 5.75 }
///     ],
///     "agents": [
///         {
///             "rank": 1,
///             "fitness": 231.42,
///             "seed": 1234567,
///             "layers": [
///                 {
///                     "neurons": [
///                         { "bias": 0.0123, "weights": [0.51, -0.22, 0.08] }
///                     ]
///                 }
///             ]
///         }
///     ]
/// }
/// </code>
/// The input layer has no weights, so each agent's layers start from the first hidden layer, and each neuron has one
/// weight per neuron in the layer before it. Numbers are written in full, so a saved network loads back exactly.
/// </summary>
public static class PopulationFile
{
    public const string Format = "perceptron-population";
    public const int Version = 1;

    /// <summary>Where saved populations go: inside the project in the editor, so they can be assigned as assets.</summary>
    public static string DefaultFolder =>
        Application.isEditor
            ? Path.Combine(Application.dataPath, "Data", "Populations")
            : Path.Combine(Application.persistentDataPath, "Populations");

    #region Data

    [Serializable]
    public class PopulationData
    {
        public string format;
        public int version;
        public string trainer;
        public string savedAt;
        // The generation these agents ran in, or -1 if unknown
        public int generation = -1;
        public LayerData[] layers;
        // Every generation up to and including this one; empty in files saved before history was kept
        public GenerationRecord[] history;
        public AgentData[] agents;
    }

    /// <summary>How one generation went: the best fitness, and the course it was set on.</summary>
    [Serializable]
    public class GenerationRecord
    {
        public int generation;
        public string course;
        public float bestFitness;

        public GenerationRecord() { }

        public GenerationRecord(int generation, string course, float bestFitness)
        {
            this.generation = generation;
            this.course = course;
            this.bestFitness = bestFitness;
        }
    }

    [Serializable]
    public class LayerData
    {
        public int neurons;
        public string activation;
    }

    [Serializable]
    public class AgentData
    {
        public int rank;
        // Fitness in the generation it was saved from; 0 if the file leaves it out
        public float fitness;
        public int seed;
        public NeuronLayerData[] layers;
    }

    [Serializable]
    public class NeuronLayerData
    {
        public NeuronData[] neurons;
    }

    [Serializable]
    public class NeuronData
    {
        public float bias;
        public float[] weights;
    }

    #endregion

    #region Saving

    /// <summary>A network and how it did, in the order they should be written (best first).</summary>
    public readonly struct Entry
    {
        public readonly MultiLayerPerceptron Perceptron;
        public readonly float Fitness;

        public Entry(MultiLayerPerceptron perceptron, float fitness)
        {
            Perceptron = perceptron;
            Fitness = fitness;
        }
    }

    public static string ToJson(string trainer, int generation, LayerParams[] layers,
        IReadOnlyList<GenerationRecord> history, IReadOnlyList<Entry> entries)
    {
        StringBuilder json = new StringBuilder();

        json.Append("{\n");
        json.Append($"    \"format\": \"{Format}\",\n");
        json.Append($"    \"version\": {Version},\n");
        json.Append($"    \"trainer\": \"{Escape(trainer)}\",\n");
        json.Append($"    \"savedAt\": \"{DateTime.Now:yyyy-MM-ddTHH:mm:ss}\",\n");
        json.Append($"    \"generation\": {generation},\n");

        json.Append("    \"layers\": [\n");
        for (int l = 0; l < layers.Length; l++)
        {
            json.Append($"        {{ \"neurons\": {layers[l].NeuronCount}, \"activation\": \"{layers[l].ActivationFunctionType}\" }}");
            json.Append(l < layers.Length - 1 ? ",\n" : "\n");
        }
        json.Append("    ],\n");

        json.Append("    \"history\": [\n");
        for (int g = 0; g < history.Count; g++)
        {
            GenerationRecord record = history[g];

            json.Append($"        {{ \"generation\": {record.generation}, \"course\": \"{Escape(record.course)}\", \"bestFitness\": {Number(record.bestFitness)} }}");
            json.Append(g < history.Count - 1 ? ",\n" : "\n");
        }
        json.Append("    ],\n");

        json.Append("    \"agents\": [\n");
        for (int a = 0; a < entries.Count; a++)
        {
            SerialPerceptron network = entries[a].Perceptron.ExportPerceptron();

            json.Append("        {\n");
            json.Append($"            \"rank\": {a + 1},\n");
            json.Append($"            \"fitness\": {Number(entries[a].Fitness)},\n");
            json.Append($"            \"seed\": {entries[a].Perceptron.Seed},\n");
            json.Append("            \"layers\": [\n");

            int neuronIndex = 0;
            for (int l = 1; l < layers.Length; l++)
            {
                json.Append("                {\n");
                json.Append("                    \"neurons\": [\n");

                for (int n = 0; n < layers[l].NeuronCount; n++, neuronIndex++)
                {
                    SerialNeuron neuron = network.SerialNeurons[neuronIndex];

                    json.Append($"                        {{ \"bias\": {Number(neuron.Bias)}, \"weights\": [");
                    for (int w = 0; w < neuron.Weights.Length; w++)
                    {
                        json.Append(w > 0 ? ", " : "");
                        json.Append(Number(neuron.Weights[w]));
                    }
                    json.Append("] }");
                    json.Append(n < layers[l].NeuronCount - 1 ? ",\n" : "\n");
                }

                json.Append("                    ]\n");
                json.Append(l < layers.Length - 1 ? "                },\n" : "                }\n");
            }

            json.Append("            ]\n");
            json.Append(a < entries.Count - 1 ? "        },\n" : "        }\n");
        }
        json.Append("    ]\n");
        json.Append("}\n");

        return json.ToString();
    }

    private static string Escape(string text) =>
        (text ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    /// <summary>Shortest text that reads back as exactly the same float.</summary>
    private static string Number(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return "0";

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    #endregion

    #region Loading

    /// <summary>Read a population file, checking it matches the network the trainer expects.</summary>
    /// <param name="error">Why the file can't be used, as a sentence about it ("it has no agents"), or null if it can.</param>
    public static PopulationData FromJson(string json, LayerParams[] expectedLayers, out string error)
    {
        PopulationData data;

        try
        {
            data = JsonUtility.FromJson<PopulationData>(json);
        }
        catch (Exception exception)
        {
            error = $"it isn't valid JSON ({exception.Message})";
            return null;
        }

        error = Validate(data, expectedLayers);

        if (error != null)
            return null;

        data.history ??= Array.Empty<GenerationRecord>();
        return data;
    }

    private static string Validate(PopulationData data, LayerParams[] expectedLayers)
    {
        if (data == null || data.format != Format)
            return $"it isn't a population file (its \"format\" should be \"{Format}\")";

        if (data.version > Version)
            return $"it was saved in a newer format (version {data.version}) than this one reads ({Version})";

        if (data.layers == null || data.layers.Length != expectedLayers.Length)
            return $"it has {data.layers?.Length ?? 0} layers but the network has {expectedLayers.Length}";

        for (int l = 0; l < expectedLayers.Length; l++)
        {
            LayerParams expected = expectedLayers[l];
            LayerData layer = data.layers[l];

            if (layer.neurons != expected.NeuronCount || layer.activation != expected.ActivationFunctionType.ToString())
            {
                return $"its layer {l} is {layer.neurons} {layer.activation} neurons but the network's is " +
                       $"{expected.NeuronCount} {expected.ActivationFunctionType}";
            }
        }

        if (data.agents == null || data.agents.Length == 0)
            return "it has no agents";

        for (int a = 0; a < data.agents.Length; a++)
        {
            NeuronLayerData[] layers = data.agents[a].layers;

            if (layers == null || layers.Length != expectedLayers.Length - 1)
                return $"its agent {a + 1} has {layers?.Length ?? 0} layers of neurons, expected {expectedLayers.Length - 1}";

            for (int l = 1; l < expectedLayers.Length; l++)
            {
                NeuronData[] neurons = layers[l - 1].neurons;

                if (neurons == null || neurons.Length != expectedLayers[l].NeuronCount)
                    return $"its agent {a + 1}, layer {l} has {neurons?.Length ?? 0} neurons, expected {expectedLayers[l].NeuronCount}";

                foreach (NeuronData neuron in neurons)
                {
                    if (neuron.weights == null || neuron.weights.Length != expectedLayers[l - 1].NeuronCount)
                        return $"its agent {a + 1}, layer {l} has a neuron with {neuron.weights?.Length ?? 0} weights, expected {expectedLayers[l - 1].NeuronCount}";
                }
            }
        }

        return null;
    }

    /// <summary>A new, independent network from one of the file's agents.</summary>
    public static MultiLayerPerceptron CreatePerceptron(AgentData agent, LayerParams[] layers)
    {
        List<SerialNeuron> neurons = new List<SerialNeuron>();

        foreach (NeuronLayerData layer in agent.layers)
        {
            foreach (NeuronData neuron in layer.neurons)
                neurons.Add(new SerialNeuron((float[])neuron.weights.Clone(), neuron.bias));
        }

        SerialPerceptron network = new SerialPerceptron(layers, neurons.ToArray(), WeightInitialisationType.Manual);

        return MultiLayerPerceptron.CreatePerceptron(network, agent.seed);
    }

    #endregion
}
