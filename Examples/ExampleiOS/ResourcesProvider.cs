using AssetManager;

namespace ExampleiOS;

public class ResourcesProvider : IResourcesProvider
{
	public Task<string> LoadTextAsync(string path)
	{
		return Task.FromResult(File.ReadAllText(GetBundlePath(path)));
	}

	public Task<byte[]> LoadBytesAsync(string path)
	{
		return Task.FromResult(File.ReadAllBytes(GetBundlePath(path)));
	}

	private static string GetBundlePath(string path)
		=> Path.Combine(Foundation.NSBundle.MainBundle.BundlePath, path);
}
