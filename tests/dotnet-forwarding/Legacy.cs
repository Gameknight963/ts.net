namespace Moving;

public static class Api
{
    public static Packet Make(int value) => new(value);
    public static Packet.Tag Tag(Packet packet) => new(packet.Value + 1);
    public static Box<Packet> Wrap(Packet packet) => new(packet);
}
