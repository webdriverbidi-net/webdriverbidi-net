using System.IO.Pipes;
using System.Text;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: TestPipeServer <readPipeHandle> <writePipeHandle> [response1] [response2] ...");
    return 1;
}

string readPipeHandle = args[0];
string writePipeHandle = args[1];

// Given as a response, makes the application close its end of the pipe it reads from, and stay running.
const string CloseReadPipe = "--close-read-pipe";

CancellationTokenSource cancellationSource = new();
using PipeStream pipeReader = new AnonymousPipeClientStream(PipeDirection.In, readPipeHandle);
using PipeStream pipeWriter = new AnonymousPipeClientStream(PipeDirection.Out, writePipeHandle);

// Sets up ability to quit process by sending a keystroke to the stdin of the console.
_ = Task.Run(() =>
{
    Console.Read();
    cancellationSource.Cancel();
});

// Define a reasonable buffer size.
byte[] buffer = new byte[16 * 1024]; // 16 KB buffer

using MemoryStream memoryStream = new();

bool isReadPipeClosed = args.Contains(CloseReadPipe);
if (isReadPipeClosed)
{
    pipeReader.Dispose();
    Console.Write("<closed>");
}

_ = Task.Run(async () =>
{
    while (!isReadPipeClosed && !cancellationSource.IsCancellationRequested)
    {
        try
        {
            int bytesRead = await pipeReader.ReadAsync(buffer, cancellationSource.Token);
            if (bytesRead == 0)
            {
                // The pipe is at end of file; reading it again returns immediately and spins.
                Console.Write("<end of pipe>");
                break;
            }

            int startIndex = 0;
            for (int byteIndex = 0; byteIndex < bytesRead; byteIndex++)
            {
                if (buffer[byteIndex] == 0)
                {
                    if (byteIndex > startIndex)
                    {
                        memoryStream.Write(buffer, startIndex, byteIndex - startIndex);
                    }

                    if (memoryStream.Length > 0)
                    {
                        byte[] messageData = memoryStream.ToArray();
                        memoryStream.SetLength(0);
                        Console.Write(Encoding.UTF8.GetString(messageData));
                    }

                    startIndex = byteIndex + 1;
                }
            }

            // Bytes after the last terminator belong to a message this read did not finish; without
            // this, a message spanning two reads is echoed with everything before its last terminator
            // missing.
            if (startIndex < bytesRead)
            {
                memoryStream.Write(buffer, startIndex, bytesRead - startIndex);
            }
        }
        catch (Exception)
        {
            // Deliberately catching all exceptions here, as
            // this app is a simple app for testing.
        }
    }
});

// Send responses if provided
if (args.Length > 2)
{
    for (int index = 2; index < args.Length; index++)
    {
        if (args[index] == CloseReadPipe)
        {
            continue;
        }

        string toSend = args[index].Replace("\\0", "\0");
        byte[] output = Encoding.UTF8.GetBytes(toSend);
        await pipeWriter.WriteAsync(output);
        if (Array.IndexOf(output, Convert.ToByte(0)) < 0)
        {
            byte[] nullTerminator = [0];
            await pipeWriter.WriteAsync(nullTerminator);
        }

        await pipeWriter.FlushAsync();
    }
}

// Wait for cancellation
await Task.Run(() => cancellationSource.Token.WaitHandle.WaitOne());

return 0;
