using System;

using Terraria;
using TerrariaApi.Server;

namespace Crossplay
{
    /// <summary>
    /// Drops outgoing item packets that carry an item id the receiving client cannot
    /// understand, i.e. an item introduced after the release the client is running.
    /// </summary>
    internal static class ItemFilter
    {
        // Absolute offsets inside the raw packet: 2 bytes of length, 1 byte of message
        // id, then the payload written by NetMessage.SendData.
        //
        //   msg 5  (PlayerSlot)     byte player, short slot, short stack, byte prefix,
        //                           short type, bits
        //   msg 21 (ItemDrop)       short slot, Vector2 position, Vector2 velocity,
        //   msg 90 (UpdateItemDrop) short stack, byte prefix, bits, short type
        private const int PlayerSlotNetIdOffset = 9;
        private const int ItemDropNetIdOffset = 25;

        internal static void OnSendBytes(SendBytesEventArgs args)
        {
            if (args.Handled || args.Buffer == null)
            {
                return;
            }

            int offset = args.Offset;
            int count = args.Count;
            if (count < 12 || offset < 0 || offset + count > args.Buffer.Length)
            {
                return;
            }

            int netIdOffset;
            switch (args.Buffer[offset + 2])
            {
                case 5: // PlayerSlot
                    netIdOffset = offset + PlayerSlotNetIdOffset;
                    break;
                case 21: // ItemDrop
                case 90: // UpdateItemDrop
                    netIdOffset = offset + ItemDropNetIdOffset;
                    break;
                default:
                    return;
            }

            if (netIdOffset + 2 > offset + count)
            {
                return;
            }

            CrossplayPlugin plugin = CrossplayPlugin.Instance;
            if (plugin == null)
            {
                return;
            }

            int player = PlayerIndexOf(args.Socket);
            if (player < 0)
            {
                return;
            }

            int clientVersion = plugin.ClientVersions[player];
            // -1: the client is on our own release, 0: no connect request seen yet.
            if (clientVersion <= 0)
            {
                return;
            }
            // Same or newer release: it understands every item this server can produce.
            if (clientVersion >= Main.curRelease)
            {
                return;
            }
            // Unknown (older) release: we have no item table for it, so do nothing
            // rather than guess and hide valid items.
            if (!plugin.MaxItems.TryGetValue(clientVersion, out int maxItemId))
            {
                return;
            }

            int itemNetId = args.Buffer[netIdOffset] | (args.Buffer[netIdOffset + 1] << 8);
            if (itemNetId > maxItemId)
            {
                plugin.Log($"Dropping item {itemNetId} for index {player}: {CrossplayPlugin.Label(clientVersion)} only knows items up to {maxItemId}.",
                    debug: true);
                args.Handled = true;
            }
        }

        private static int PlayerIndexOf(RemoteClient socket)
        {
            if (socket == null)
            {
                return -1;
            }

            int id = socket.Id;
            if (id >= 0 && id < Netplay.Clients.Length && ReferenceEquals(Netplay.Clients[id], socket))
            {
                return id;
            }

            // RemoteClient.Id is not populated on every code path, fall back to a scan.
            return Array.IndexOf(Netplay.Clients, socket);
        }
    }
}
