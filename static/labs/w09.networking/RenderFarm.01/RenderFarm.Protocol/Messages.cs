using RenderFarm.Tracing;

namespace RenderFarm.Protocol;

public abstract record Message;

// worker -> server: the first message after connecting
public sealed record Hello(string WorkerName, int Cores) : Message;

// server -> worker: the scene and the camera, sent once
public sealed record JobMessage(RenderJob Job) : Message;

// server -> worker: render this tile and send back its pixels
public sealed record TileAssignment(Tile Tile) : Message;

// server -> worker: all tiles are done, disconnect
public sealed record NoMoreWork : Message;
