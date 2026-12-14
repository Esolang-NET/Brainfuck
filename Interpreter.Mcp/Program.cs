using Esolang.Brainfuck.Interpreter.Mcp;

using var cancellationTokenSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellationTokenSource.Cancel();
};
return await BrainfuckMcpServer.RunAsync(cancellationTokenSource.Token);
