namespace ID660
{
    public interface IFileDialogService
    {
        string? OpenVideoFile();

        string? SaveVideoFile(string suggestedPath);
    }
}
