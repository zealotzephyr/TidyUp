# TidyUp

Windows desktop tool (C# + WPF) that scans for and deletes files. Reply in Thai.

- `src/Core.cs`: logic. `src/App.cs` and `src/MainWindow.xaml`: user interface. `src/Strings.cs`: text.
- Build: `build.cmd`. Build and run the tests: `build.cmd test`.
- It uses the C# compiler that ships with Windows, so keep to C# 5 syntax.

## Git

When a task is finished and `build.cmd test` passes, commit with a clear message and push to `origin`.
Do not push unfinished or broken work. Never commit secrets, logs, settings or `.exe` files, and never force-push.
