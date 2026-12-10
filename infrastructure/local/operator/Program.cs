using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

const string socketYolu = "/run/tbp-teslim/teslim.sock";
const int azami = 4096;
var satir = await Console.In.ReadLineAsync();
if (string.IsNullOrEmpty(satir) || satir.Length > azami || satir.Any(c => c is < '!' or > '~'))
    return 2;

var veri = Encoding.ASCII.GetBytes(satir);
try
{
    using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
    await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketYolu));
    var cerceve = new byte[4 + veri.Length];
    BinaryPrimitives.WriteUInt32BigEndian(cerceve, (uint)veri.Length);
    veri.CopyTo(cerceve, 4);
    var gonderilen = 0;
    while (gonderilen < cerceve.Length)
        gonderilen += await socket.SendAsync(cerceve.AsMemory(gonderilen), SocketFlags.None);
    socket.Shutdown(SocketShutdown.Send);
    var ack = new byte[1];
    using var butce = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    if (await socket.ReceiveAsync(ack, SocketFlags.None, butce.Token) != 1 || ack[0] != (byte)'K') return 3;
    return 0;
}
catch (Exception hata) when (hata is SocketException or OperationCanceledException)
{
    return 4;
}
finally
{
    CryptographicOperations.ZeroMemory(veri);
}
