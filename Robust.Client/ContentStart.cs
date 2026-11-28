namespace Robust.Client
{
    public static class ContentStart
    {
        public static void Start(string[] args)
        {
            GameController.Start(args, new GameControllerOptions(), true);
        }

        public static void StartLibrary(string[] args, GameControllerOptions options)
        {
            GameController.Start(args, options, true, null);
        }
    }
}
