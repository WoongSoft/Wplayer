namespace ID660
{
    public sealed class VideoExportFormatOption
    {
        public VideoExportFormatOption(string name, string extension, string description)
        {
            Name = name;
            Extension = extension;
            Description = description;
        }

        public string Name { get; }

        public string Extension { get; }

        public string Description { get; }
    }

    public sealed class VideoExportChoiceOption
    {
        public VideoExportChoiceOption(string name, string value, string description)
        {
            Name = name;
            Value = value;
            Description = description;
        }

        public string Name { get; }

        public string Value { get; }

        public string Description { get; }
    }

    public sealed class VideoExportResolutionOption
    {
        public VideoExportResolutionOption(string name, int? width, int? height, string description, bool isCustom = false)
        {
            Name = name;
            Width = width;
            Height = height;
            Description = description;
            IsCustom = isCustom;
        }

        public string Name { get; }

        public int? Width { get; }

        public int? Height { get; }

        public string Description { get; }

        public bool IsCustom { get; }

        public bool IsOriginal => !IsCustom && !Width.HasValue && !Height.HasValue;
    }

    public sealed class VideoExportOptions
    {
        public string ContainerExtension { get; init; } = ".mp4";

        public string VideoCodec { get; init; } = "libx264";

        public string PixelFormat { get; init; } = "yuv420p";

        public string Preset { get; init; } = "medium";

        public int Crf { get; init; } = 23;

        public bool IncludeAudio { get; init; } = true;

        public int? Width { get; init; }

        public int? Height { get; init; }
    }
}
