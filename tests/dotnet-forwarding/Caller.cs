using System;
using Moving;

Packet packet = new(42);
if (!ReferenceEquals(packet, Bridge.Transfer.roundtrip(packet)) ||
    typeof(Bridge.Transfer).GetMethod("roundtrip").ReturnType != typeof(Packet) ||
    typeof(Packet).Assembly.GetName().Name != "Moved")
    throw new Exception("Type forwarding lost the packet identity");
