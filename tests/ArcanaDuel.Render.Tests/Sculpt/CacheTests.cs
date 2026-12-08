using System.Diagnostics;
using System.IO;

namespace ArcanaDuel.Render.Tests;

public class CacheTests
{
    private static readonly string OutDir = Path.Combine(Path.GetTempPath(), "arcanaduel-sculpt-bench");

    private static string FreshFolder()
    {
        string f = Path.Combine(Path.GetTempPath(), "sculptcache", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(f);
        return f;
    }

    [Fact]
    public void Same_Key_Warm_Loads_Without_Remeshing()
    {
        string folder = FreshFolder();
        try
        {
            var cache = new MeshCache(folder);
            var part = new SculptPart("fig", SampleSculpts.TestFigure(), new DetailSettings(0.06f));

            Mesh cold = cache.GetOrBuild(part, out bool warm1);
            Assert.False(warm1);
            Assert.Equal(1, cache.Builds);

            Mesh warm = cache.GetOrBuild(part, out bool warm2);
            Assert.True(warm2);
            Assert.Equal(1, cache.Builds); // no second mesh
            Assert.Equal(cold.Vertices.Length, warm.Vertices.Length);
            Assert.Equal(cold.Indices.Length, warm.Indices.Length);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Changed_Key_Rebuilds()
    {
        string folder = FreshFolder();
        try
        {
            var cache = new MeshCache(folder);
            var a = new SculptPart("s", SampleSculpts.Sphere(1f), new DetailSettings(0.08f));
            var b = new SculptPart("s", SampleSculpts.Sphere(1.2f), new DetailSettings(0.08f)); // different radius

            cache.GetOrBuild(a, out _);
            Assert.Equal(1, cache.Builds);
            cache.GetOrBuild(b, out bool warm);
            Assert.False(warm);
            Assert.Equal(2, cache.Builds);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Roster_Builds_In_Parallel_With_Progress()
    {
        string folder = FreshFolder();
        try
        {
            var cache = new MeshCache(folder);
            var parts = new List<SculptPart>
            {
                new("sphere", SampleSculpts.Sphere(1f), new DetailSettings(0.08f)),
                new("union", SampleSculpts.TwoColorUnion(0.3f), new DetailSettings(0.08f)),
                new("figure", SampleSculpts.TestFigure(), new DetailSettings(0.08f)),
            };

            int lastDone = 0;
            var meshes = cache.BuildRoster(parts, (done, total) =>
            {
                Assert.Equal(parts.Count, total);
                lastDone = Math.Max(lastDone, done);
            });

            Assert.Equal(3, meshes.Count);
            Assert.Equal(3, lastDone);
            Assert.Equal(3, cache.Builds);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Cold_Vs_Warm_Timing_Is_Reported()
    {
        string folder = FreshFolder();
        try
        {
            var cache = new MeshCache(folder);
            var part = new SculptPart("fig", SampleSculpts.TestFigure(), new DetailSettings(0.045f));

            var sw = Stopwatch.StartNew();
            cache.GetOrBuild(part, out _);
            sw.Stop();
            double coldMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            cache.GetOrBuild(part, out bool warm);
            sw.Stop();
            double warmMs = sw.Elapsed.TotalMilliseconds;

            Assert.True(warm);
            Assert.True(warmMs < coldMs, $"warm {warmMs:F2}ms not faster than cold {coldMs:F2}ms");

            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "cache-bench.txt"),
                $"test figure (voxel 0.045)\ncold build: {coldMs:F2} ms\nwarm load:  {warmMs:F2} ms\nspeedup:    {coldMs / warmMs:F1}x\n");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
