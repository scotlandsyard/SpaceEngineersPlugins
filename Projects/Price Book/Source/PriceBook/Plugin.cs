using System;
using VRage.Plugins;

namespace PriceBook;

public class Plugin : IPlugin, IDisposable
{
	public const string Name = "Price Book";

	public void Init(object gameInstance)
	{
		StoreWatch.Apply();
	}

	public void Update()
	{
	}

	public void Dispose()
	{
		StoreWatch.Remove();
	}
}
