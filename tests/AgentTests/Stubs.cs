// What the engine asks of the window. There is none here.
namespace NoFilterGPT.Code
{
    static class App
    {
        public static void LogCrash(string where, Exception? ex) => Console.WriteLine("CRASH " + where + ": " + ex);
    }
}

namespace NoFilterGPT.Code.Services
{
    public static class ToolRunner
    {
        public static Func<string, MiniTools.Picture?, CancellationToken, Task<string>>? Ask { get; set; }
        public static Task<MiniTools.Result> Run(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel) =>
            Task.FromException<MiniTools.Result>(new MiniTools.Refused("Tools are not run in these tests."));
    }
}
