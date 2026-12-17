using System; using System.Collections.Generic; using System.Windows.Forms;
namespace ModbusScanner { public partial class MainForm {
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XSLAVE") == null) return;
    Shown += (s, e) => {
      tabs.SelectedTab = slavePage;
      var l = new List<Tag>();
      Func<string,int,DataType,Tag> T = (n,a,t) => new Tag { Name=n, Slave=10, Area=Area.HoldingRegister, Address=a, Type=t, Order=WordOrder.ABCD };
      l.Add(T("Curent L1",2999,DataType.Float32)); l.Add(T("Curent L2",3001,DataType.Float32)); l.Add(T("Curent L3",3003,DataType.Float32));
      l.Add(T("Tensiune 1",3027,DataType.Float32)); l.Add(T("Tensiune 2",3029,DataType.Float32)); l.Add(T("Tensiune 3",3031,DataType.Float32));
      l.Add(T("Putere Activa",3059,DataType.Float32)); l.Add(T("Energia Activa",45099,DataType.Float32)); l.Add(T("Frecventa",3109,DataType.Float32));
      l.Add(T("Rata CT",2029,DataType.UInt16));
      lock (simLock) simPoints.Clear();
      SlaveLoadTags(l, "test");
      lock (simLock) {
        for (int i = 0; i < 3; i++) { var p = simPoints[i]; p.Sim = SimKind.Sinus; p.Min = 5; p.Max = 8; p.Period = 20 + i * 3; }
        for (int i = 3; i < 6; i++) { var p = simPoints[i]; p.Sim = SimKind.Aleator; p.Min = 228; p.Max = 235; p.Period = 1; }
        simPoints[6].Sim = SimKind.Rampa; simPoints[6].Min = 2; simPoints[6].Max = 4.5; simPoints[6].Period = 30;
        simPoints[7].Sim = SimKind.Contor; simPoints[7].Min = 49132; simPoints[7].Max = 1; simPoints[7].Period = 2;
        simPoints[8].Sim = SimKind.Aleator; simPoints[8].Min = 49.95; simPoints[8].Max = 50.05; simPoints[8].Period = 1;
        simPoints[9].Value = 5; WritePoint(simPoints[9], 5);
      }
      FillSlaveGrid(false);
      tbSUnits.Text = "10"; nSTcpPort.Value = 5050; chkSStrict.Checked = true;
      StartSlave();
    };
  } } }
