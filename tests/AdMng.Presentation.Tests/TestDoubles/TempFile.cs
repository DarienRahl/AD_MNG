namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>Temporary files of the tests.</summary>
internal static class TempFile
{
    /// <summary>
    /// Deletes a file that a background read may still hold open: a stopped or superseded read is abandoned, not waited
    /// for, and Windows refuses the delete until the file is closed.
    /// </summary>
    public static void Delete(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < 200)
            {
                Thread.Sleep(25);
            }
        }
    }

    /// <inheritdoc cref="Delete"/>
    public static async Task DeleteAsync(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < 200)
            {
                await Task.Delay(25, TestContext.Current.CancellationToken);
            }
        }
    }
}
