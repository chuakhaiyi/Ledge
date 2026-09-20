namespace Ledge.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--search-worker")
            return args.Length == 3 ? Ledge.Search.SearchWorker.Run(args[1], args[2]) : 2;
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
