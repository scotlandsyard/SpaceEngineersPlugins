using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using VRageMath;

namespace PriceBook;

/// <summary>Where a store's data came from.</summary>
public enum Source
{
	/// <summary>You opened the store's screen yourself.</summary>
	Seen,
	/// <summary>Read from a CSV file someone exported.</summary>
	Import,
	/// <summary>Read from a faction Price Board (later).</summary>
	Board
}

/// <summary>One line in a store: something it sells (an offer) or buys (an order).</summary>
public class Listing
{
	/// <summary>Definition type without "MyObjectBuilder_", e.g. "Ingot"; "Prefab" for ships, "Gas" for gas without an item.</summary>
	public string TypeId = "";

	public string SubtypeId = "";

	/// <summary>True if the store sells it to you, false if the store buys it from you.</summary>
	public bool Sells;

	/// <summary>Credits per unit, as the store showed it.</summary>
	public long Price;

	public int Amount;

	[XmlIgnore]
	public string Key => TypeId + "/" + SubtypeId;
}

/// <summary>What one store block showed the last time its data came in.</summary>
public class StoreRecord
{
	public long BlockId;

	public string StoreName = "";

	public string GridName = "";

	public string FactionTag = "";

	public double X, Y, Z;

	/// <summary>When the data was seen, UTC ticks.</summary>
	public long SeenUtcTicks;

	/// <summary>An NPC economy station (prices may include the faction-relation bonus).</summary>
	public bool Npc;

	public Source Source;

	public List<Listing> Listings = new List<Listing>();

	[XmlIgnore]
	public Vector3D Position => new Vector3D(X, Y, Z);

	[XmlIgnore]
	public DateTime SeenUtc => new DateTime(SeenUtcTicks, DateTimeKind.Utc);
}

/// <summary>The saved file for one world.</summary>
public class BookFile
{
	public int Version = 1;

	public List<StoreRecord> Stores = new List<StoreRecord>();
}
