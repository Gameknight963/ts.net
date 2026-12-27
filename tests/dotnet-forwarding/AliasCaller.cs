extern alias first;
extern alias second;

first::Moving.Packet packet = new(73);
second::Moving.Packet result = Aliases.Api.copy(packet);
if (result.Value != 73) throw new System.Exception("Incorrect aliased CLR call");
