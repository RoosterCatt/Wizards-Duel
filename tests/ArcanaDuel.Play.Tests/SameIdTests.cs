using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using Xunit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Computers only duel each other when these three libraries have the same ids (GameStamp), and the Windows and Linux files are built in different folders.</summary>
public sealed class SameIdTests
{
    /// <summary>A type that only its own file sees carries a number made of the path of that file, so every build folder gives another id. The generated regular expressions are such types
    /// (found 2026-12-30, before an upload).</summary>
    [Fact]
    public void Nothing_in_the_shared_libraries_depends_on_the_folder_they_are_built_in()
    {
        foreach (var library in new[] { typeof(DuelEngine).Assembly, typeof(SampleContent).Assembly, typeof(Settings).Assembly })
        {
            Assert.True(library.GetTypes().Length > 20);
            Assert.DoesNotContain(library.GetTypes().Select(t => t.Name), n => n.StartsWith('<') && n.Contains(">F", System.StringComparison.Ordinal));
        }
    }
}
