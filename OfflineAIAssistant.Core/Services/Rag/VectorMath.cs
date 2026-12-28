using System.Numerics;
using System.Runtime.InteropServices;

namespace OfflineAIAssistant.Services.Rag;

/// <summary>
/// Vector helpers for similarity search. Embeddings are stored with length 1, so the dot product of two
/// stored vectors is their cosine similarity.
/// Vectors are saved as raw float32 bytes in the machine's byte order. Android (ARM64) and Windows (x64) are both little-endian.
/// </summary>
public static class VectorMath
{
    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length)
        {
            throw new ArgumentException($"Vectors must have the same length ({a.Length} and {b.Length}).");
        }

        var sum = 0f;
        var i = 0;

        if (Vector.IsHardwareAccelerated && a.Length >= Vector<float>.Count)
        {
            var width = Vector<float>.Count;
            var accumulator = Vector<float>.Zero;
            for (; i <= a.Length - width; i += width)
            {
                accumulator += new Vector<float>(a.Slice(i, width)) * new Vector<float>(b.Slice(i, width));
            }

            sum = Vector.Sum(accumulator);
        }

        for (; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    public static float Norm(ReadOnlySpan<float> vector) => MathF.Sqrt(Dot(vector, vector));

    /// <summary>Cosine similarity for vectors of any length. Returns 0 if either vector is all zeros.</summary>
    public static float Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var denominator = Norm(a) * Norm(b);
        return denominator == 0f ? 0f : Dot(a, b) / denominator;
    }

    /// <summary>Returns a copy scaled to length 1.</summary>
    /// <exception cref="ArgumentException">The vector is empty, all zeros, or contains NaN or infinity.</exception>
    public static float[] Normalize(ReadOnlySpan<float> vector)
    {
        if (vector.IsEmpty)
        {
            throw new ArgumentException("A vector cannot be empty.");
        }

        foreach (var value in vector)
        {
            if (!float.IsFinite(value))
            {
                throw new ArgumentException("A vector cannot contain NaN or infinity.");
            }
        }

        var norm = Norm(vector);
        if (norm == 0f)
        {
            throw new ArgumentException("A vector of all zeros cannot be normalized.");
        }

        var result = new float[vector.Length];
        for (var i = 0; i < vector.Length; i++)
        {
            result[i] = vector[i] / norm;
        }

        return result;
    }

    public static byte[] ToBytes(ReadOnlySpan<float> vector) => MemoryMarshal.AsBytes(vector).ToArray();

    public static float[] FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % sizeof(float) != 0)
        {
            throw new ArgumentException("The byte count must be a multiple of 4.");
        }

        return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }
}
