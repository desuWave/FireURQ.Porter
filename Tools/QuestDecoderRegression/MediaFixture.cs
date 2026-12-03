#if TEST_QUEST_CODE
internal partial class MediaFixture
{
    private readonly MediaCalls f_CurContext = new();
    private void NotAvailableWhileMenuBuild() { }

    private sealed class MediaCalls
    {
        public List<string> Calls { get; } = [];
        public void MusicPlay(string file, int fade) => Calls.Add($"music {file} {fade}");
        public void MusicStop(int fade) => Calls.Add($"music stop {fade}");
        public void SoundStop(string file) => Calls.Add($"stop {file}");
        public void SoundPlay(string file, int volume, bool loop) => Calls.Add($"play {file} {volume} {loop}");
    }

    internal static void CheckCommands()
    {
        var media = new MediaFixture();
        media.HandleMusic("  02 , 400 ");
        media.HandleMusic("0,10");
        media.HandleMusic("");
        media.HandlePlay("loop 42,999");
        media.HandlePlay(" stop intro.wav ");
        media.HandlePlay("voice.ogg,");
        media.HandlePlay("1,,12");
        string[] expected = ["music 02.mid 400", "music stop 10", "play 42.wav 255 True",
            "stop intro.wav", "play voice.ogg 255 False", "play 1.wav 255 False"];
        if (!media.f_CurContext.Calls.SequenceEqual(expected))
            throw new InvalidDataException(string.Join(", ", media.f_CurContext.Calls));
        Console.WriteLine("Generated music and sound commands passed.");
    }
}
#endif
