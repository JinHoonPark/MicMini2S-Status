using System.ComponentModel;

namespace MicMiniStatus;

enum Link { NoReceiver, NoDriver, Failed, Connected }

record Status(Link Link, IReadOnlyList<Transmitter> Transmitters, string? Error = null);

/// <summary>수신기를 찾아 상태를 계속 읽고, 빠졌다 꽂히면 다시 연결한다.</summary>
static class ReceiverMonitor
{
    public static void Run(Action<Status> report)
    {
        while (true)
        {
            try
            {
                using var receiver = Receiver.Open();
                if (receiver == null)
                    report(new Status(DriverInstaller.FindControlInterface() == null ? Link.NoReceiver : Link.NoDriver, []));
                else
                    while (true)
                        foreach (byte[] frame in receiver.Read())
                            if (Protocol.ParseStatus(frame) is { } transmitters)
                                report(new Status(Link.Connected, transmitters));
            }
            catch (Win32Exception error)
            {
                report(new Status(Link.Failed, [], error.Message));
            }
            Thread.Sleep(2000);
        }
    }
}
