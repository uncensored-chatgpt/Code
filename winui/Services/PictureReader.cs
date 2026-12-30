namespace NoFilterGPT.Code.Services;

// The mini-tool "Analyze": answers a question about a picture. It uses the account's daily picture readings first.
// When those are used up, or nobody is signed in, the model that is chosen on the Code page answers instead.
public static class PictureReader
{
    public const string Usual = "Describe this picture in detail.";
    // Words to start from, for somebody who does not want to type.
    public static readonly (string Label, string Words)[] Ready =
    [
        ("Describe it", Usual),
        ("Read the text", "Write down all the text in this picture, exactly as it is."),
        ("What is this?", "What is this? Name it and say in a few sentences what is known about it."),
        ("Prompt to recreate it", "Write a prompt for an image generator that would recreate this picture: subject, style, light, colors and framing."),
        ("Explain the error", "This is a screenshot. Explain the error in it and how to fix it."),
        ("Turn it into code", "Describe this design so that a programmer can rebuild it: layout, colors, fonts, spacing and every text."),
    ];

    // The name of the model that answered last, for the line below the result.
    public static string Model { get; set; } = "";

    // modelFirst: for self-made tools, whose questions belong to the chosen model. The readings then help out when it cannot see.
    public static async Task<MiniTools.Result> Run(MiniTools.Picture picture, string question, bool modelFirst, CancellationToken cancel)
    {
        question = question.Trim().Length > 0 ? question.Trim() : Usual;
        async Task<MiniTools.Result> ByModel(string why)
        {
            var text = await (ToolRunner.Ask ?? throw new MiniTools.Refused("The AI cannot be asked right now."))(question, picture, cancel).ConfigureAwait(false);
            return new MiniTools.Result(text) { Note = why.Length > 0 || !Account.SignedIn ? (why.Length > 0 ? why + " " : "") + "Answered by " + Model + "." : "" };
        }
        if (!Account.SignedIn)
            return await ByModel("").ConfigureAwait(false);
        if (modelFirst)
        {
            try { return await ByModel("").ConfigureAwait(false); }
            catch (MiniTools.Refused) { return new MiniTools.Result(await MiniTools.ReadPicture(picture, question, cancel).ConfigureAwait(false)); }
        }
        try { return new MiniTools.Result(await MiniTools.ReadPicture(picture, question, cancel).ConfigureAwait(false)); }
        catch (MiniTools.Refused first)
        {
            var why = Why(first);
            try { return await ByModel(why).ConfigureAwait(false); }
            catch (MiniTools.Refused second) { throw new MiniTools.Refused(why + " " + second.Message, first.More == "pro" ? "pro" : ""); }
        }
    }

    public static string Why(MiniTools.Refused ex) => ex.More.Length > 0 ? "Your picture readings for today are used up." : "NoFilterGPT could not read the picture this time.";
}
