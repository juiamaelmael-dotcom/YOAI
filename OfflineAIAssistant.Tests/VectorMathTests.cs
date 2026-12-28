using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class VectorMathTests
{
    [Fact]
    public void Dot_product_of_small_vectors()
    {
        Assert.Equal(32f, VectorMath.Dot(new float[] { 1, 2, 3 }, new float[] { 4, 5, 6 }));
    }

    [Fact]
    public void Dot_product_matches_a_plain_loop_for_a_long_vector_with_a_tail()
    {
        // 37 is not a multiple of any SIMD width, so the leftover (tail) numbers are tested as well.
        var random = new Random(42);
        var a = Enumerable.Range(0, 37).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
        var b = Enumerable.Range(0, 37).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
        double expected = 0;
        for (var i = 0; i < a.Length; i++)
        {
            expected += (double)a[i] * b[i];
        }

        Assert.Equal(expected, VectorMath.Dot(a, b), precision: 4);
    }

    [Fact]
    public void Dot_product_of_different_lengths_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => VectorMath.Dot(new float[] { 1, 2 }, new float[] { 1, 2, 3 }));
    }

    [Fact]
    public void Cosine_is_one_for_the_same_direction_zero_for_orthogonal_and_minus_one_for_opposite()
    {
        Assert.Equal(1f, VectorMath.Cosine(new float[] { 1, 2 }, new float[] { 2, 4 }), precision: 5);
        Assert.Equal(0f, VectorMath.Cosine(new float[] { 1, 0 }, new float[] { 0, 1 }), precision: 5);
        Assert.Equal(-1f, VectorMath.Cosine(new float[] { 1, 2 }, new float[] { -1, -2 }), precision: 5);
    }

    [Fact]
    public void Cosine_with_a_zero_vector_is_zero()
    {
        Assert.Equal(0f, VectorMath.Cosine(new float[] { 0, 0 }, new float[] { 1, 2 }));
    }

    [Fact]
    public void Normalize_gives_length_one_and_keeps_the_direction()
    {
        var normalized = VectorMath.Normalize(new float[] { 3, 4 });

        Assert.Equal(0.6f, normalized[0], precision: 5);
        Assert.Equal(0.8f, normalized[1], precision: 5);
        Assert.Equal(1f, VectorMath.Norm(normalized), precision: 5);
    }

    [Fact]
    public void Normalize_does_not_change_the_input()
    {
        var input = new float[] { 3, 4 };

        VectorMath.Normalize(input);

        Assert.Equal(new float[] { 3, 4 }, input);
    }

    [Fact]
    public void Normalize_rejects_vectors_that_cannot_be_used()
    {
        Assert.Throws<ArgumentException>(() => VectorMath.Normalize(Array.Empty<float>()));
        Assert.Throws<ArgumentException>(() => VectorMath.Normalize(new float[] { 0, 0, 0 }));
        Assert.Throws<ArgumentException>(() => VectorMath.Normalize(new[] { 1f, float.NaN }));
        Assert.Throws<ArgumentException>(() => VectorMath.Normalize(new[] { 1f, float.PositiveInfinity }));
    }

    [Fact]
    public void Bytes_round_trip_and_use_four_bytes_per_number()
    {
        var vector = new[] { 0.25f, -1.5f, 3.75f, 0f };

        var bytes = VectorMath.ToBytes(vector);

        Assert.Equal(16, bytes.Length);
        Assert.Equal(vector, VectorMath.FromBytes(bytes));
    }

    [Fact]
    public void Bytes_that_are_not_a_whole_number_of_floats_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => VectorMath.FromBytes(new byte[] { 1, 2, 3 }));
    }
}
