using Raylib_cs;

class Program
{
    static void Main()
    {
        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.MaximizedWindow);
        Raylib.InitWindow(1100, 650, "AI Code Studio - Raylib_cs");
        Raylib.SetExitKey(KeyboardKey.Null); // Prevent Escape from closing the main IDE window
        Raylib.SetTargetFPS(60);


        Color windowBg = new Color(20, 20, 22, 255);

        var state = new AppState();
        var pages = new PageManager(state);

        pages.AddPage(new BeginProjectPage(state));
        pages.AddPage(new ProjectViewPage(state));
        pages.AddPage(new PromptLogPage(state));
        pages.AddPage(new DiffPage(state));
        pages.AddPage(new RunGamePage(state));
        pages.AddPage(new UndoPage(state));
        pages.AddPage(new ViewPromptLogPage(state));

        while (!Raylib.WindowShouldClose())
        {
            pages.Update();

            Raylib.BeginDrawing();
            Raylib.ClearBackground(windowBg);
            pages.Draw();
            Raylib.EndDrawing();
        }

        Raylib.CloseWindow();
    }
}
