using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using System.Xml;

class Fila
{
    public string Area, Elemento, Valor, Estado;
}

class Problema
{
    public string Origen, Mensaje, Ayuda;
    public int Veces;
    public int Nivel = 1;
    public List<DateTime> Fechas = new List<DateTime>();

    public string Clave() { return Origen + (Veces == 0 ? Mensaje.Split(':')[0] : ""); }

    public DateTime Ultima() { return Fechas.Count == 0 ? DateTime.MinValue : Fechas[0]; }

    // Orientación: el registro de Windows no dice quién causó el error.
    string Uso()
    {
        string x = (Origen + " " + Mensaje).ToLowerInvariant();
        if (x.Contains("kernel-power") || x.Contains("6008") || x.Contains("apagados inesperados"))
            return "Puede deberse al uso, si se apagó con el botón, desconectándolo o dejando agotar la batería.\r\n"
                + "1. Guarda tu trabajo.\r\n2. Ve a Inicio > Encendido > Apagar.\r\n3. Espera a que las luces se apaguen antes de desconectar.\r\n4. Conecta el cargador cuando la batería llegue a 20 %.\r\n"
                + "Si no hiciste nada de eso, puede ser una falla del equipo o un corte de luz.";
        if (x.Contains("estado: espacio"))
            return "Suele deberse a la acumulación de archivos.\r\n1. Vacía la Papelera y revisa Descargas.\r\n2. Desinstala lo que no uses.\r\n3. Repite esta limpieza cada mes.";
        if (x.Contains("estado: memoria ram") || x.Contains("estado: procesador"))
            return "Puede deberse a tener muchos programas o pestañas abiertos.\r\n1. Cierra lo que no estés usando.\r\n2. En el Administrador de tareas, desactiva programas de inicio innecesarios.";
        if (x.Contains("windowsupdate"))
            return "Puede pasar si se apaga o pierde internet durante una actualización.\r\n1. Conecta el cargador e internet.\r\n2. Abre Windows Update y deja que termine.\r\n3. Reinicia cuando lo pida; no lo apagues a la fuerza.";
        if (x.Contains("application error") || x.Contains("application hang"))
            return "No siempre es del usuario.\r\n1. Guarda y cierra bien los programas.\r\n2. Mantenlos actualizados.\r\n3. Instala solo desde la web oficial.";
        return "No hay señales de que este error se deba al usuario. Sigue los pasos de abajo.";
    }

    public string Texto()
    {
        StringBuilder t = new StringBuilder();
        t.AppendLine("¿SE DEBE AL USO? CÓMO HACERLO BIEN");
        t.AppendLine(Uso());
        t.AppendLine();
        t.AppendLine("QUÉ EVALUAR Y CÓMO CORREGIR");
        t.AppendLine(Ayuda);
        t.AppendLine();
        if (Fechas.Count > 0)
        {
            t.AppendLine("ÚLTIMAS VECES (máximo 10)");
            foreach (DateTime f in Fechas) t.AppendLine(f.ToString("yyyy-MM-dd HH:mm:ss"));
            t.AppendLine();
        }
        t.AppendLine("MENSAJE COMPLETO");
        t.AppendLine(Mensaje.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        return t.ToString();
    }
}

class Indicador
{
    public string Nombre, Texto, Etiqueta;
    public double Porcentaje;
}

class Grafico : Panel
{
    public List<Indicador> Barras = new List<Indicador>();

    public Grafico()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnScroll(ScrollEventArgs e)
    {
        base.OnScroll(e);
        Invalidate();
    }
}

// Consulta al controlador grafico a traves de Windows (gdi32), sin programas externos.
static class Gpu
{
    [StructLayout(LayoutKind.Sequential)]
    struct Adaptador { public uint Handle; public uint LuidBajo; public int LuidAlto; public uint Fuentes; public int Preferido; }

    [StructLayout(LayoutKind.Sequential)]
    struct Enumeracion { public uint Cantidad; public IntPtr Adaptadores; }

    [StructLayout(LayoutKind.Sequential)]
    struct Consulta { public uint Handle; public int Tipo; public IntPtr Datos; public uint Tamano; }

    [StructLayout(LayoutKind.Sequential)]
    struct Cierre { public uint Handle; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Registro
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Nombre;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Bios;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Dac;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Chip;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Nodo
    {
        public uint Numero, Fisico;
        public ulong Frecuencia, Maxima, MaximaOC;
        public uint Voltaje, VoltajeMax, VoltajeMaxOC;
        public ulong Latencia, Reservado;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Placa
    {
        public uint Fisico;
        public ulong Memoria, MemoriaMax, MemoriaMaxOC, AnchoBanda, AnchoPcie;
        public uint Ventilador, Potencia, Temperatura;
        public byte Estado;
    }

    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Enumeracion e);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Consulta c);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref Cierre c);

    static bool Preguntar<T>(uint handle, int tipo, ref T datos) where T : struct
    {
        int tamano = Marshal.SizeOf(typeof(T));
        IntPtr memoria = Marshal.AllocHGlobal(tamano);
        try
        {
            Marshal.StructureToPtr(datos, memoria, false);
            Consulta c = new Consulta();
            c.Handle = handle; c.Tipo = tipo; c.Datos = memoria; c.Tamano = (uint)tamano;
            if (D3DKMTQueryAdapterInfo(ref c) != 0) return false;
            datos = (T)Marshal.PtrToStructure(memoria, typeof(T));
            return true;
        }
        finally { Marshal.FreeHGlobal(memoria); }
    }

    static string Mhz(ulong hz) { return Math.Round(hz / 1000000.0) + " MHz"; }

    // Devuelve filas { dato, valor } solo con lo que el controlador informa.
    public static List<string[]> Leer()
    {
        List<string[]> filas = new List<string[]>();
        List<string> vistos = new List<string>();
        Enumeracion e = new Enumeracion();
        if (D3DKMTEnumAdapters2(ref e) != 0 || e.Cantidad == 0) return filas;
        int paso = Marshal.SizeOf(typeof(Adaptador));
        e.Adaptadores = Marshal.AllocHGlobal(paso * (int)e.Cantidad);
        try
        {
            if (D3DKMTEnumAdapters2(ref e) != 0) return filas;
            for (int i = 0; i < e.Cantidad; i++)
            {
                Adaptador a = (Adaptador)Marshal.PtrToStructure(new IntPtr(e.Adaptadores.ToInt64() + i * paso), typeof(Adaptador));
                try
                {
                    Registro r = new Registro();
                    if (!Preguntar(a.Handle, 8, ref r) || r.Nombre.Contains("Basic Render") || vistos.Contains(r.Nombre)) continue;
                    vistos.Add(r.Nombre);

                    Nodo n = new Nodo();
                    if (Preguntar(a.Handle, 61, ref n) && n.Maxima > 0)
                    {
                        filas.Add(new string[] { "Velocidad del chip: " + r.Nombre,
                            "Actual " + Mhz(n.Frecuencia) + ", máxima " + Mhz(Math.Max(n.Maxima, n.MaximaOC)) });
                    }
                    Placa p = new Placa();
                    if (Preguntar(a.Handle, 62, ref p))
                    {
                        if (p.MemoriaMax > 0)
                            filas.Add(new string[] { "Velocidad de la memoria de video: " + r.Nombre, "Actual " + Mhz(p.Memoria) + ", máxima " + Mhz(p.MemoriaMax) });
                        if (p.Temperatura > 0)
                            filas.Add(new string[] { "Temperatura: " + r.Nombre, (p.Temperatura / 10.0) + " °C" });
                    }
                }
                finally
                {
                    Cierre c = new Cierre();
                    c.Handle = a.Handle;
                    D3DKMTCloseAdapter(ref c);
                }
            }
        }
        finally { Marshal.FreeHGlobal(e.Adaptadores); }
        return filas;
    }
}

class Ventana : Form
{
    ListView lista = new ListView();
    Button actualizar = new Button();
    Label tarjetaCpu, tarjetaRam, tarjetaDisco, tarjetaBateria, tarjetaAlertas;
    Button guardar = new Button();
    CheckBox automatico = new CheckBox();
    Label resumen = new Label();
    Timer reloj = new Timer();
    BackgroundWorker trabajo = new BackgroundWorker();
    Button verHistorial = new Button();
    string historial;
    List<string> pendientes = new List<string>();
    static List<Fila> desgaste;
    static DateTime leidoDesgaste;
    static List<Fila> lentos;
    static DateTime leidoLentos;
    Ventana()
    {
        Text = "Estado del equipo";
        Size = new Size(1150, 760);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);

        FlowLayoutPanel barra = new FlowLayoutPanel();
        barra.Dock = DockStyle.Top;
        barra.AutoSize = true;
        barra.Padding = new Padding(5);
        actualizar.Text = "Actualizar";
        actualizar.AutoSize = true;
        guardar.Text = "Guardar informe";
        guardar.AutoSize = true;
        guardar.Enabled = false;
        verHistorial.Text = "Abrir carpeta del historial";
        verHistorial.AutoSize = true;
        historial = RutaHistorial();
        automatico.Text = "Actualizar cada 2 horas";
        automatico.AutoSize = true;
        barra.Controls.AddRange(new Control[] { actualizar, guardar, verHistorial, automatico });

        resumen.Dock = DockStyle.Bottom;
        resumen.Height = 30;
        resumen.TextAlign = ContentAlignment.MiddleLeft;

        lista.Dock = DockStyle.Fill;
        lista.View = View.Details;
        lista.FullRowSelect = true;
        lista.ShowItemToolTips = true;
        lista.Columns.Add("Componente", 160);
        lista.Columns.Add("Elemento", 280);
        lista.Columns.Add("Valor", 360);
        lista.Columns.Add("Estado", 100);

        TabControl pestanas = new TabControl();
        pestanas.Dock = DockStyle.Fill;
        TabPage estado = new TabPage("Estado automático");
        estado.Controls.Add(lista);
        estado.Controls.Add(barra);
        FlowLayoutPanel tarjetas = new FlowLayoutPanel();
        tarjetas.Dock = DockStyle.Top;
        tarjetas.AutoSize = true;
        tarjetas.Padding = new Padding(4);
        tarjetaCpu = Tarjeta(tarjetas, "Procesador en uso");
        tarjetaRam = Tarjeta(tarjetas, "Memoria en uso");
        tarjetaDisco = Tarjeta(tarjetas, "Espacio libre en Windows");
        tarjetaBateria = Tarjeta(tarjetas, "Desgaste de batería");
        tarjetaAlertas = Tarjeta(tarjetas, "Puntos por revisar");
        estado.Controls.Add(tarjetas);
        pestanas.Padding = new Point(20, 8);
        pestanas.TabPages.Add(estado);
        pestanas.TabPages.Add(PaginaDrivers());
        pestanas.TabPages.Add(PaginaErrores());
        pestanas.TabPages.Add(PaginaVida());
        pestanas.TabPages.Add(PaginaInfo());
        Controls.Add(pestanas);
        Controls.Add(resumen);
        Panel encabezado = new Panel();
        encabezado.Dock = DockStyle.Top;
        encabezado.Height = 68;
        encabezado.BackColor = Color.FromArgb(26, 54, 93);
        Label titulo = new Label();
        titulo.Text = "Estado de tu equipo";
        titulo.Font = new Font("Segoe UI Semibold", 17);
        titulo.ForeColor = Color.White;
        titulo.AutoSize = true;
        titulo.Location = new Point(16, 6);
        Label sub = new Label();
        sub.Text = "Revisa la salud del PC, sus controladores y los errores por corregir";
        sub.ForeColor = Color.Gainsboro;
        sub.AutoSize = true;
        sub.Location = new Point(19, 42);
        encabezado.Controls.Add(titulo);
        encabezado.Controls.Add(sub);
        actualizar.Click += delegate { Leer(); };
        guardar.Click += delegate { Guardar(); };
        reloj.Interval = 2 * 60 * 60 * 1000;
        reloj.Tick += delegate { Leer(); };
        automatico.CheckedChanged += delegate { reloj.Enabled = automatico.Checked; };
        trabajo.DoWork += delegate(object s, DoWorkEventArgs e) { e.Result = Recoger(); };
        trabajo.RunWorkerCompleted += Mostrar;
        verHistorial.Click += delegate
        {
            try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(historial) + "\""); }
            catch (Exception ex) { MessageBox.Show("No se pudo abrir: " + ex.Message); }
        };
        automatico.Checked = true;
        Estilo(this);
        Controls.Add(encabezado);
        Ajustar(lista, 2);
        Ajustar(drivers, 0);
        Ajustar(errores, 2);
        Ajustar(informacion, 1);
        Shown += delegate { Leer(); LeerErrores(); RevisarDrivers(); MostrarInfo(); };
    }

    static Label Tarjeta(Control donde, string nombre)
    {
        Panel caja = new Panel();
        caja.Size = new Size(205, 82);
        caja.Margin = new Padding(6);
        caja.BackColor = Color.White;
        Label titulo = new Label();
        titulo.Text = nombre;
        titulo.ForeColor = Color.DimGray;
        titulo.Dock = DockStyle.Top;
        titulo.Height = 28;
        titulo.Padding = new Padding(8, 6, 0, 0);
        Label valor = new Label();
        valor.Text = "...";
        valor.Font = new Font("Segoe UI Semibold", 17);
        valor.Dock = DockStyle.Fill;
        valor.TextAlign = ContentAlignment.MiddleLeft;
        valor.Padding = new Padding(6, 0, 0, 0);
        caja.Controls.Add(valor);
        caja.Controls.Add(titulo);
        donde.Controls.Add(caja);
        return valor;
    }

    static void Pintar(Label valor, string texto, bool alerta)
    {
        valor.Text = texto;
        valor.ForeColor = alerta ? Color.Firebrick : Color.FromArgb(26, 54, 93);
        valor.Parent.BackColor = alerta ? Color.MistyRose : Color.White;
    }

    void ActualizarTarjetas(List<Fila> filas, int alertas)
    {
        Pintar(tarjetaCpu, "Sin dato", false);
        Pintar(tarjetaRam, "Sin dato", false);
        Pintar(tarjetaDisco, "Sin dato", false);
        Pintar(tarjetaBateria, "Sin dato", false);
        string unidad = "Unidad " + Path.GetPathRoot(Environment.SystemDirectory);
        foreach (Fila f in filas)
        {
            bool alerta = f.Estado == "REVISAR";
            if (f.Area == "Procesador" && f.Elemento == "Uso actual") Pintar(tarjetaCpu, f.Valor, alerta);
            if (f.Area == "Memoria RAM" && f.Elemento == "Uso") Pintar(tarjetaRam, f.Valor.Split(new string[] { " de " }, StringSplitOptions.None)[0], alerta);
            if (f.Area == "Espacio" && f.Elemento.Equals(unidad, StringComparison.OrdinalIgnoreCase)) Pintar(tarjetaDisco, f.Valor.Split('(')[0].Replace(" libres", "").Trim(), alerta);
            if (f.Area == "Bateria" && f.Elemento == "Desgaste 1" && f.Estado != "Sin dato") Pintar(tarjetaBateria, f.Valor, alerta);
        }
        Pintar(tarjetaAlertas, alertas.ToString(), alertas > 0);
    }

    static void Estilo(Control raiz)
    {
        foreach (Control c in raiz.Controls)
        {
            Button b = c as Button;
            if (b != null)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.BackColor = Color.FromArgb(37, 99, 235);
                b.ForeColor = Color.White;
                b.Padding = new Padding(10, 4, 10, 4);
                b.Margin = new Padding(6);
                b.Cursor = Cursors.Hand;
            }
            TabPage t = c as TabPage;
            if (t != null)
            {
                t.UseVisualStyleBackColor = false;
                t.BackColor = Color.FromArgb(243, 246, 250);
            }
            ListView v = c as ListView;
            if (v != null)
            {
                v.BorderStyle = BorderStyle.None;
                ImageList alto = new ImageList();
                alto.ImageSize = new Size(1, 28);
                v.SmallImageList = alto;
            }
            if (c is CheckBox) c.Margin = new Padding(10, 12, 0, 0);
            Estilo(c);
        }
    }

    // La columna indicada ocupa el espacio que sobre.
    static void Ajustar(ListView v, int flexible)
    {
        v.SizeChanged += delegate
        {
            int otras = 0;
            for (int i = 0; i < v.Columns.Count; i++)
                if (i != flexible) otras += v.Columns[i].Width;
            v.Columns[flexible].Width = Math.Max(250, v.ClientSize.Width - otras - 4);
        };
    }

    void Leer()
    {
        if (trabajo.IsBusy) return;
        actualizar.Enabled = false;
        resumen.Text = "Leyendo el equipo...";
        trabajo.RunWorkerAsync();
    }

    void Mostrar(object s, RunWorkerCompletedEventArgs e)
    {
        actualizar.Enabled = true;
        if (e.Error != null) { resumen.Text = "Error: " + e.Error.Message; return; }

        int alertas = 0, sinDato = 0;
        lista.BeginUpdate();
        int arriba = lista.TopItem == null ? 0 : lista.TopItem.Index;
        lista.Items.Clear();
        foreach (Fila f in (List<Fila>)e.Result)
        {
            ListViewItem item = new ListViewItem(new string[] { f.Area, f.Elemento, f.Valor, f.Estado });
            item.ToolTipText = f.Elemento + ": " + f.Valor;
            if (f.Estado == "REVISAR") { item.BackColor = Color.MistyRose; alertas++; }
            if (f.Estado == "Sin dato") { item.BackColor = Color.LightYellow; sinDato++; }
            lista.Items.Add(item);
        }
        lista.EndUpdate();
        if (arriba > 0 && arriba < lista.Items.Count) lista.TopItem = lista.Items[arriba];
        guardar.Enabled = true;
        resumen.Text = "Puntos por revisar: " + alertas + "   |   Sin dato: " + sinDato + "   |   Leido: " + DateTime.Now.ToLongTimeString();
        actuales = (List<Fila>)e.Result;
        ActualizarTarjetas(actuales, alertas);
        if (!trabajoVida.IsBusy) trabajoVida.RunWorkerAsync(actuales);
        MostrarErrores();
        if ((DateTime.Now - leidoEventos).TotalMinutes >= 5) LeerErrores();
        resumen.Text += "   |   " + GuardarHistorial((List<Fila>)e.Result, alertas, sinDato);
    }

    void Guardar()
    {
        SaveFileDialog d = new SaveFileDialog();
        d.Filter = "Texto (*.txt)|*.txt";
        d.FileName = "informe_pc.txt";
        if (d.ShowDialog() != DialogResult.OK) return;
        StringBuilder t = new StringBuilder();
        t.AppendLine("INFORME DEL EQUIPO - " + DateTime.Now);
        foreach (ListViewItem i in lista.Items)
            t.AppendLine(i.Text + " | " + i.SubItems[1].Text + " | " + i.SubItems[2].Text + " | " + i.SubItems[3].Text);
        try { File.WriteAllText(d.FileName, t.ToString(), Encoding.UTF8); }
        catch (Exception ex) { MessageBox.Show("No se pudo guardar: " + ex.Message); }
    }

    ListView drivers = new ListView();
    ListView errores = new ListView();
    TextBox detalle = new TextBox();
    Label avisoDrivers = new Label();
    Label avisoErrores = new Label();
    Button buscarDrivers = new Button();
    Button instalar = new Button();
    Button reparar = new Button();
    BackgroundWorker trabajoReparar = new BackgroundWorker();
    TextBox salidaReparacion;
    BackgroundWorker trabajoInstalar = new BackgroundWorker();
    Label rojo = new Label();
    Label amarillo = new Label();
    Label verde = new Label();
    Button releerErrores = new Button();
    BackgroundWorker trabajoDrivers = new BackgroundWorker();
    BackgroundWorker trabajoEventos = new BackgroundWorker();
    List<Problema> eventos = new List<Problema>();
    List<Fila> actuales = new List<Fila>();
    string firmaErrores = "";
    DateTime leidoEventos = DateTime.Now;

    static void Preparar(ListView v, string[] columnas)
    {
        v.Dock = DockStyle.Fill;
        v.View = View.Details;
        v.FullRowSelect = true;
        v.HideSelection = false;
        v.MultiSelect = false;
        v.ShowItemToolTips = true;
        foreach (string c in columnas)
        {
            string[] x = c.Split(':');
            v.Columns.Add(x[0], int.Parse(x[1]));
        }
    }

    static FlowLayoutPanel Barra(params Control[] controles)
    {
        FlowLayoutPanel b = new FlowLayoutPanel();
        b.Dock = DockStyle.Top;
        b.AutoSize = true;
        b.Controls.AddRange(controles);
        return b;
    }

    Button Abrir(string texto, string programa)
    {
        Button b = new Button();
        b.Text = texto;
        b.AutoSize = true;
        b.Click += delegate
        {
            try { Process.Start(programa); }
            catch (Exception ex) { MessageBox.Show("No se pudo abrir: " + ex.Message); }
        };
        return b;
    }

    TabPage PaginaDrivers()
    {
        TabPage pagina = new TabPage("Controladores");
        Preparar(drivers, new string[] { "Dispositivo:300", "Fabricante:160", "Versión:130", "Fecha:90", "Estado:260" });
        buscarDrivers.Text = "Revisar controladores y buscar actualizaciones";
        buscarDrivers.AutoSize = true;
        buscarDrivers.Click += delegate { RevisarDrivers(); };
        avisoDrivers.Dock = DockStyle.Bottom;
        avisoDrivers.Height = 45;
        pagina.Controls.Add(drivers);
        pagina.Controls.Add(Barra(buscarDrivers, instalar, Abrir("Abrir Windows Update", "ms-settings:windowsupdate"), Abrir("Administrador de dispositivos", "devmgmt.msc")));
        pagina.Controls.Add(avisoDrivers);
        instalar.Text = "Instalar actualización seleccionada";
        instalar.AutoSize = true;
        instalar.Click += delegate { Instalar(); };
        trabajoInstalar.DoWork += delegate(object s, DoWorkEventArgs a) { a.Result = InstalarActualizacion((string[])a.Argument); };
        trabajoInstalar.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs a)
        {
            instalar.Enabled = true;
            buscarDrivers.Enabled = true;
            string texto = a.Error != null ? "No se pudo instalar: " + a.Error.Message : (string)a.Result;
            avisoDrivers.Text = texto;
            MessageBox.Show(texto, "Actualización de controlador");
            RevisarDrivers();
        };
        trabajoDrivers.DoWork += delegate(object s, DoWorkEventArgs a) { a.Result = LeerDrivers(); };
        trabajoDrivers.RunWorkerCompleted += MostrarDrivers;
        return pagina;
    }

    void RevisarDrivers()
    {
        if (trabajoDrivers.IsBusy || trabajoInstalar.IsBusy) return;
        instalar.Enabled = false;
        buscarDrivers.Enabled = false;
        avisoDrivers.Text = "Revisando y consultando Windows Update. Puede tardar varios minutos...";
        trabajoDrivers.RunWorkerAsync();
    }

    static List<string[]> LeerDrivers()
    {
        List<string[]> filas = new List<string[]>();
        string aviso;

        // 1. Actualizaciones de controladores que ofrece Windows Update
        try
        {
            dynamic sesion = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            dynamic buscador = sesion.CreateUpdateSearcher();
            dynamic resultado = buscador.Search("IsInstalled=0 and Type='Driver'");
            int n = 0;
            foreach (dynamic u in resultado.Updates)
            {
                string titulo = Convert.ToString((object)u.Title);
                string fabricante = "", fecha = "";
                try { fabricante = Convert.ToString((object)u.DriverProvider); } catch { }
                try { fecha = ((DateTime)u.DriverVerDate).ToString("yyyy-MM-dd"); } catch { }
                string codigo = Convert.ToString((object)u.Identity.UpdateID);
                string licencia = "";
                if (!(bool)u.EulaAccepted) licencia = Convert.ToString((object)u.EulaText);
                filas.Add(new string[] { titulo, fabricante, "", fecha, "ACTUALIZACIÓN DISPONIBLE", codigo, licencia });
                n++;
            }
            aviso = "Windows Update ofrece " + n + " actualizaciones. El fabricante del equipo puede tener otras más nuevas.";
        }
        catch (Exception e) { aviso = "No se pudo consultar Windows Update: " + e.Message; }

        // 2. Dispositivos con error
        Dictionary<string, string> conError = new Dictionary<string, string>();
        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                foreach (ManagementObject o in b.Get())
                    conError[o["DeviceID"] + ""] = o["ConfigManagerErrorCode"] + "";

            // 3. Controladores instalados
            HashSet<string> listados = new HashSet<string>();
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_PnPSignedDriver"))
                foreach (ManagementObject o in b.Get())
                {
                    if (o["DeviceName"] == null) continue;
                    string id = o["DeviceID"] + "";
                    string fecha = o["DriverDate"] == null ? "" : (o["DriverDate"] + "").Substring(0, 8).Insert(6, "-").Insert(4, "-");
                    string estado = "Instalado, sin error";
                    if (conError.ContainsKey(id)) { estado = "CON ERROR (código " + conError[id] + ")"; listados.Add(id); }
                    filas.Add(new string[] { o["DeviceName"] + "", o["Manufacturer"] + "", o["DriverVersion"] + "", fecha, estado });
                }
            foreach (KeyValuePair<string, string> p in conError)
                if (!listados.Contains(p.Key)) filas.Add(new string[] { p.Key, "", "", "", "CON ERROR (código " + p.Value + ")" });
        }
        catch (Exception e) { aviso += " No se pudo leer la lista instalada: " + e.Message; }

        filas.Add(new string[] { aviso });
        return filas;
    }

    void MostrarDrivers(object s, RunWorkerCompletedEventArgs e)
    {
        buscarDrivers.Enabled = true;
        instalar.Enabled = true;
        if (e.Error != null) { avisoDrivers.Text = "Error: " + e.Error.Message; return; }
        List<string[]> filas = (List<string[]>)e.Result;
        avisoDrivers.Text = filas[filas.Count - 1][0];
        filas.RemoveAt(filas.Count - 1);
        filas.Sort(delegate(string[] a, string[] b)
        {
            int x = Orden(a[4]).CompareTo(Orden(b[4]));
            return x != 0 ? x : string.Compare(a[0], b[0]);
        });
        drivers.BeginUpdate();
        drivers.Items.Clear();
        foreach (string[] f in filas)
        {
            ListViewItem item = new ListViewItem(new string[] { f[0], f[1], f[2], f[3], f[4] });
            item.Tag = f;
            item.ToolTipText = f[0] + ": " + f[4];
            if (Orden(f[4]) == 0) item.BackColor = Color.MistyRose;
            if (Orden(f[4]) == 1) item.BackColor = Color.LightYellow;
            drivers.Items.Add(item);
        }
        drivers.EndUpdate();
    }

    void Instalar()
    {
        if (trabajoDrivers.IsBusy || trabajoInstalar.IsBusy || trabajoReparar.IsBusy) return;
        string[] f = drivers.SelectedItems.Count > 0 ? (string[])drivers.SelectedItems[0].Tag : null;
        if (f == null || f.Length < 7)
        {
            MessageBox.Show("Selecciona una fila que diga ACTUALIZACIÓN DISPONIBLE. Si no hay ninguna, Windows Update no ofrece actualizaciones; revisa la web del fabricante.");
            return;
        }
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            if (MessageBox.Show("Para instalar se necesitan permisos de administrador. ¿Reabrir el programa como administrador? Después selecciona de nuevo la actualización.", "Permisos", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Application.ExecutablePath);
                info.Verb = "runas";
                Process.Start(info);
                Close();
            }
            catch (Exception ex) { MessageBox.Show("No se pudo reabrir: " + ex.Message); }
            return;
        }
        if (MessageBox.Show("Se instalará:\r\n" + f[0] + "\r\n\r\nGuarda tu trabajo, conecta el cargador y, si puedes, crea antes un punto de restauración. ¿Continuar?", "Instalar controlador", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        if (f[6] != "")
        {
            string licencia = f[6].Length > 3000 ? f[6].Substring(0, 3000) + "..." : f[6];
            if (MessageBox.Show(licencia + "\r\n\r\n¿Aceptas estos términos de licencia?", "Licencia", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        }
        instalar.Enabled = false;
        buscarDrivers.Enabled = false;
        avisoDrivers.Text = "Descargando e instalando. No apagues el equipo...";
        trabajoInstalar.RunWorkerAsync(f);
    }

    static string InstalarActualizacion(string[] f)
    {
        dynamic sesion = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
        dynamic resultado = sesion.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver'");
        dynamic coleccion = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
        foreach (dynamic u in resultado.Updates)
        {
            if (Convert.ToString((object)u.Identity.UpdateID) != f[5]) continue;
            if (!(bool)u.EulaAccepted) u.AcceptEula();
            coleccion.Add(u);
        }
        if ((int)coleccion.Count == 0) return "Esa actualización ya no está disponible.";

        dynamic descarga = sesion.CreateUpdateDownloader();
        descarga.Updates = coleccion;
        descarga.Download();
        dynamic instalador = sesion.CreateUpdateInstaller();
        instalador.Updates = coleccion;
        dynamic fin = instalador.Install();
        int codigo = (int)fin.ResultCode;
        string texto = codigo == 2 ? "Actualización instalada correctamente."
            : codigo == 3 ? "Instalada con errores. Revisa Windows Update."
            : "La instalación no se completó (resultado " + codigo + "). Revisa Windows Update.";
        if ((bool)fin.RebootRequired) texto += " Debes reiniciar el equipo para terminar.";
        return texto;
    }

    static int Orden(string estado)
    {
        return estado.StartsWith("CON ERROR") ? 0 : estado.StartsWith("ACTUALIZ") ? 1 : 2;
    }

    TabPage PaginaErrores()
    {
        TabPage pagina = new TabPage("Errores y soluciones");
        Preparar(errores, new string[] { "Urgencia:140", "Origen:220", "Problema:340", "Veces:60", "Última vez:130" });
        detalle.Multiline = true;
        detalle.ReadOnly = true;
        detalle.ScrollBars = ScrollBars.Vertical;
        detalle.Dock = DockStyle.Bottom;
        detalle.Height = 250;
        releerErrores.Text = "Volver a leer eventos (30 días)";
        releerErrores.AutoSize = true;
        releerErrores.Click += delegate { LeerErrores(); };
        avisoErrores.AutoSize = true;
        avisoErrores.Padding = new Padding(5);
        errores.SelectedIndexChanged += delegate
        {
            if (errores.SelectedItems.Count > 0) detalle.Text = ((Problema)errores.SelectedItems[0].Tag).Texto();
        };
        PrepararReparacion();
        pagina.Controls.Add(errores);
        Label[] luces = { rojo, amarillo, verde };
        Color[] colores = { Color.Firebrick, Color.Gold, Color.ForestGreen };
        for (int i = 0; i < 3; i++)
        {
            luces[i].AutoSize = true;
            luces[i].BackColor = colores[i];
            luces[i].ForeColor = i == 1 ? Color.Black : Color.White;
            luces[i].Padding = new Padding(10, 6, 10, 6);
        }
        pagina.Controls.Add(Barra(rojo, amarillo, verde));
        pagina.Controls.Add(Barra(reparar, releerErrores, Abrir("Visor de eventos", "eventvwr.msc"), avisoErrores));
        pagina.Controls.Add(detalle);
        trabajoEventos.DoWork += delegate(object s, DoWorkEventArgs a) { a.Result = LeerEventos(); };
        trabajoEventos.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs a)
        {
            releerErrores.Enabled = true;
            if (a.Error != null) { avisoErrores.Text = "Error: " + a.Error.Message; return; }
            eventos = (List<Problema>)a.Result;
            avisoErrores.Text = "Eventos leídos: " + DateTime.Now.ToShortTimeString();
            firmaErrores = "";
            MostrarErrores();
        };
        return pagina;
    }

    void LeerErrores()
    {
        if (trabajoEventos.IsBusy) return;
        leidoEventos = DateTime.Now;
        releerErrores.Enabled = false;
        avisoErrores.Text = "Leyendo eventos...";
        trabajoEventos.RunWorkerAsync();
    }

    static List<Problema> LeerEventos()
    {
        Dictionary<string, Problema> grupos = new Dictionary<string, Problema>();
        List<Problema> lista = new List<Problema>();
        foreach (string registro in new string[] { "System", "Application" })
        {
            try
            {
                EventLogQuery q = new EventLogQuery(registro, PathType.LogName,
                    "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]");
                q.ReverseDirection = true;
                using (EventLogReader lector = new EventLogReader(q))
                {
                    EventRecord r;
                    int leidos = 0;
                    while (leidos < 5000 && (r = lector.ReadEvent()) != null)
                    {
                        using (r)
                        {
                            leidos++;
                            string clave = r.ProviderName + "|" + r.Id;
                            Problema p;
                            if (!grupos.TryGetValue(clave, out p))
                            {
                                string mensaje = null;
                                try { mensaje = r.FormatDescription(); } catch { }
                                if (string.IsNullOrEmpty(mensaje)) mensaje = "Windows no entrega descripción de este evento.";
                                p = new Problema();
                                p.Origen = r.ProviderName + " (ID " + r.Id + ")";
                                p.Mensaje = mensaje;
                                p.Ayuda = AyudaEvento(r.ProviderName, r.Id);
                                p.Nivel = r.Level.HasValue && r.Level.Value == 1 ? 2 : 1;
                                grupos.Add(clave, p);
                                lista.Add(p);
                            }
                            p.Veces++;
                            if (p.Fechas.Count < 10 && r.TimeCreated.HasValue) p.Fechas.Add(r.TimeCreated.Value);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Problema p = new Problema();
                p.Origen = "Registro " + registro;
                p.Mensaje = "No se pudo leer: " + e.Message;
                p.Ayuda = "Ejecuta el programa como administrador.";
                lista.Add(p);
            }
        }
        foreach (KeyValuePair<string, Problema> g in grupos)
        {
            string[] x = g.Key.Split('|');
            g.Value.Nivel = NivelEvento(x[0], int.Parse(x[1]), g.Value.Veces, g.Value.Nivel);
        }
        return lista;
    }

    void MostrarErrores()
    {
        List<Problema> todos = new List<Problema>();
        foreach (Fila f in actuales)
        {
            if (f.Estado != "REVISAR" && f.Estado != "Sin dato") continue;
            Problema p = new Problema();
            p.Origen = "Estado: " + f.Area;
            p.Mensaje = f.Elemento + ": " + f.Valor;
            p.Ayuda = AyudaEstado(f);
            p.Nivel = NivelEstado(f);
            todos.Add(p);
        }
        todos.AddRange(eventos);
        todos.Sort(delegate(Problema a, Problema b)
        {
            if (a.Nivel != b.Nivel) return b.Nivel.CompareTo(a.Nivel);
            return b.Veces.CompareTo(a.Veces);
        });
        int urgentes = 0, pronto = 0, leves = 0;
        foreach (Problema p in todos)
        {
            if (p.Nivel == 3) urgentes++;
            else if (p.Nivel == 2) pronto++;
            else leves++;
        }
        rojo.Text = "ROJO - Urgente: " + urgentes;
        amarillo.Text = "AMARILLO - Revisar pronto: " + pronto;
        verde.Text = "VERDE - Puede esperar: " + leves;

        StringBuilder firma = new StringBuilder();
        foreach (Problema p in todos) firma.Append(p.Clave() + p.Veces + (p.Veces == 0 ? p.Mensaje : "") + ";");
        if (firma.ToString() == firmaErrores) return;
        firmaErrores = firma.ToString();

        string elegido = errores.SelectedItems.Count > 0 ? ((Problema)errores.SelectedItems[0].Tag).Clave() : "";
        errores.BeginUpdate();
        errores.Items.Clear();
        foreach (Problema p in todos)
        {
            string corto = p.Mensaje.Replace("\r", " ").Replace("\n", " ");
            ListViewItem item = new ListViewItem(new string[] {
                p.Nivel == 3 ? "URGENTE" : p.Nivel == 2 ? "Revisar pronto" : "Puede esperar", p.Origen, corto,
                p.Veces == 0 ? "" : p.Veces.ToString(),
                p.Fechas.Count == 0 ? "Ahora" : p.Ultima().ToString("yyyy-MM-dd HH:mm") });
            item.Tag = p;
            item.BackColor = p.Nivel == 3 ? Color.LightCoral : p.Nivel == 2 ? Color.Khaki : Color.Honeydew;
            errores.Items.Add(item);
            if (p.Clave() == elegido) item.Selected = true;
        }
        errores.EndUpdate();
        if (todos.Count == 0) detalle.Text = "No se encontraron errores en las revisiones realizadas.";
    }

    // 3 = urgente (riesgo de perder datos, seguridad o hardware), 2 = pronto, 1 = puede esperar
    static int NivelEvento(string origen, int id, int veces, int base_)
    {
        string o = origen.ToLowerInvariant();
        if (o.Contains("distributedcom") && id == 10016) return 1;
        if (o == "disk" || o.Contains("ntfs") || o.Contains("whea") || o.Contains("wer-systemerrorreporting") || o.Contains("bugcheck")) return 3;
        if (o.Contains("kernel-power") && id == 41 || o == "eventlog" && id == 6008) return veces >= 3 ? 3 : 2;
        if (o.Contains("service control manager") || o == "display" || o.StartsWith("nvlddmkm") || o.StartsWith("amdkmdag") || o.StartsWith("igfx") || o.Contains("windowsupdateclient")) return 2;
        return veces >= 10 ? 2 : base_;
    }

    static int NivelEstado(Fila f)
    {
        if (f.Estado == "Sin dato") return 1;
        if (f.Area == "Disco" || f.Area == "Seguridad" || f.Elemento.StartsWith("Pantallazos")) return 3;
        if (f.Area == "Espacio") return f.Valor.Contains("(0 %)") || f.Valor.Contains("(1 %)") || f.Valor.Contains("(2 %)") || f.Valor.Contains("(3 %)") || f.Valor.Contains("(4 %)") ? 3 : 2;
        if (f.Elemento.StartsWith("Apagados"))
        {
            int n;
            return int.TryParse(f.Valor, out n) && n >= 3 ? 3 : 2;
        }
        return 2;
    }

    static bool EsAdmin()
    {
        return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    }

    void Reparar()
    {
        if (trabajoReparar.IsBusy) return;
        if (trabajoInstalar.IsBusy) { MessageBox.Show("Espera a que termine la instalación del controlador."); return; }
        if (trabajoEventos.IsBusy || actuales.Count == 0) { MessageBox.Show("Espera a que termine la lectura del equipo."); return; }
        if (!EsAdmin())
        {
            if (MessageBox.Show("Para reparar se necesitan permisos de administrador. ¿Reabrir el programa como administrador? Después pulsa de nuevo el botón.", "Permisos", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Application.ExecutablePath);
                info.Verb = "runas";
                Process.Start(info);
                Close();
            }
            catch (Exception ex) { MessageBox.Show("No se pudo reabrir: " + ex.Message); }
            return;
        }
        string aviso = "El programa va a:\r\n\r\n"
            + "- Intentar crear un punto de restauración\r\n"
            + "- Revisar discos, apagados y servicios\r\n"
            + "- Reparar archivos de Windows (DISM y sfc)\r\n"
            + "- Analizar virus con Microsoft Defender (puede eliminar o poner en cuarentena amenazas)\r\n"
            + "- Borrar archivos temporales de más de 7 días\r\n"
            + "- Limpiar la caché DNS\r\n\r\n"
            + "Puede tardar 30 minutos o más. Guarda tu trabajo y conecta el cargador. ¿Continuar?";
        if (MessageBox.Show(aviso, "Analizar y corregir", MessageBoxButtons.YesNo) != DialogResult.Yes) return;

        List<Problema> pendientesRevisar = new List<Problema>();
        foreach (ListViewItem i in errores.Items)
        {
            Problema p = (Problema)i.Tag;
            if (p.Nivel >= 2) pendientesRevisar.Add(p);
        }

        Form ventana = new Form();
        ventana.Text = "Análisis y corrección";
        ventana.Size = new Size(820, 600);
        ventana.StartPosition = FormStartPosition.CenterParent;
        ventana.Font = Font;
        TextBox salida = new TextBox();
        salida.Multiline = true;
        salida.ReadOnly = true;
        salida.ScrollBars = ScrollBars.Vertical;
        salida.Dock = DockStyle.Fill;
        salida.BackColor = Color.White;
        ventana.Controls.Add(salida);
        ventana.FormClosing += delegate(object s, FormClosingEventArgs a)
        {
            if (trabajoReparar.IsBusy && a.CloseReason == CloseReason.UserClosing)
            {
                a.Cancel = true;
                MessageBox.Show("La reparación sigue en curso. Espera a que termine.");
            }
        };
        salidaReparacion = salida;
        reparar.Enabled = false;
        instalar.Enabled = false;
        ventana.Show(this);
        trabajoReparar.RunWorkerAsync(pendientesRevisar);
    }

    void PrepararReparacion()
    {
        reparar.Text = "Analizar y corregir automáticamente";
        reparar.AutoSize = true;
        reparar.Click += delegate { Reparar(); };
        trabajoReparar.WorkerReportsProgress = true;
        trabajoReparar.DoWork += delegate(object s, DoWorkEventArgs a) { EjecutarReparacion((List<Problema>)a.Argument); };
        trabajoReparar.ProgressChanged += delegate(object s, ProgressChangedEventArgs a)
        {
            if (!salidaReparacion.IsDisposed) salidaReparacion.AppendText((string)a.UserState + "\r\n");
        };
        trabajoReparar.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs a)
        {
            reparar.Enabled = true;
            instalar.Enabled = true;
            if (salidaReparacion.IsDisposed) return;
            if (a.Error != null) salidaReparacion.AppendText("\r\nSe interrumpió: " + a.Error.Message + "\r\n");
            try
            {
                string ruta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "reparacion_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".txt");
                File.WriteAllText(ruta, salidaReparacion.Text, Encoding.UTF8);
                salidaReparacion.AppendText("\r\nInforme guardado en: " + ruta + "\r\n");
            }
            catch (Exception ex) { salidaReparacion.AppendText("\r\nNo se pudo guardar el informe: " + ex.Message + "\r\n"); }
            Leer();
            LeerErrores();
        };
        FormClosing += delegate(object s, FormClosingEventArgs a)
        {
            if (trabajoReparar.IsBusy)
            {
                a.Cancel = true;
                MessageBox.Show("La reparación sigue en curso. Espera a que termine.");
            }
        };
    }

    void Decir(string texto) { trabajoReparar.ReportProgress(0, texto); }

    // Devuelve el código de salida, o -1 si no se pudo ejecutar.
    static int Correr(string programa, string argumentos, Encoding codificacion, out string salida)
    {
        try
        {
            ProcessStartInfo info = new ProcessStartInfo(programa, argumentos);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            if (codificacion != null) info.StandardOutputEncoding = codificacion;
            using (Process p = Process.Start(info))
            {
                salida = p.StandardOutput.ReadToEnd().Replace("\0", "");
                p.WaitForExit();
                return p.ExitCode;
            }
        }
        catch (Exception e) { salida = e.Message; return -1; }
    }

    static string Final(string texto)
    {
        List<string> lineas = new List<string>();
        foreach (string x in texto.Split('\r', '\n'))
            if (x.Trim() != "" && !x.Contains("%")) lineas.Add("    " + x.Trim());
        if (lineas.Count > 6) lineas.RemoveRange(0, lineas.Count - 6);
        return string.Join("\r\n", lineas.ToArray());
    }

    void EjecutarReparacion(List<Problema> problemas)
    {
        List<string> manual = new List<string>();
        string s;
        string unidad = Environment.GetEnvironmentVariable("SystemDrive");

        Decir("1/8 Creando punto de restauración...");
        int c = Correr("powershell.exe", "-NoProfile -Command \"try { Checkpoint-Computer -Description 'EstadoPC' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction Stop } catch { exit 1 }\"", null, out s);
        Decir(c == 0 ? "    Creado." : "    No se creó (protección del sistema apagada o ya hay uno reciente). Se continúa.");

        Decir("2/8 Evaluando la salud de los discos...");
        AnalizarDiscos(manual);
        c = Correr("chkdsk.exe", unidad + " /scan", null, out s);
        Decir(Final(s));
        if (c != 0) manual.Add("chkdsk en " + unidad + " terminó con código " + c + ". Respalda tus datos y revisa el resultado de arriba.");

        Decir("3/8 Analizando los apagados inesperados...");
        AnalizarApagados(manual);

        Decir("4/8 Reparando la imagen de Windows (DISM). Puede tardar bastante...");
        c = Correr("DISM.exe", "/Online /Cleanup-Image /RestoreHealth", null, out s);
        Decir(Final(s));
        if (c != 0 && c != 3010) manual.Add("DISM no terminó bien (código " + c + "). Verifica internet y vuelve a intentarlo.");

        Decir("5/8 Verificando archivos del sistema (sfc)...");
        c = Correr("sfc.exe", "/scannow", Encoding.Unicode, out s);
        Decir(Final(s));
        if (c != 0) manual.Add("sfc reportó un problema (código " + c + "). Reinicia y ejecuta otra vez este botón.");

        Decir("6/8 Analizando virus con Microsoft Defender...");
        string defender = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
        c = Correr(defender, "-Scan -ScanType 1", null, out s);
        Decir(Final(s));
        if (c != 0) manual.Add("El análisis de Defender no quedó limpio o no se pudo ejecutar. Abre Seguridad de Windows (o tu antivirus) y revisa.");

        Decir("7/8 Reiniciando servicios automáticos que fallaron...");
        try
        {
            int n = 0;
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_Service WHERE StartMode='Auto' AND State='Stopped' AND ExitCode<>0 AND ExitCode<>1077"))
                foreach (ManagementObject o in b.Get())
                {
                    n++;
                    bool ok = Correr("net.exe", "start \"" + o["Name"] + "\"", null, out s) == 0;
                    Decir("    " + o["DisplayName"] + ": " + (ok ? "iniciado" : "no inició"));
                    if (!ok) manual.Add("El servicio " + o["DisplayName"] + " no inicia. Actualiza o reinstala el programa al que pertenece.");
                }
            if (n == 0) Decir("    No hay servicios caídos con error.");
        }
        catch (Exception e) { Decir("    No se pudo revisar: " + e.Message); }

        Decir("8/8 Limpiando temporales y caché DNS...");
        long liberado = Limpiar(new DirectoryInfo(Path.GetTempPath()))
            + Limpiar(new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")));
        Decir("    Espacio liberado: " + Math.Round(liberado / 1048576.0) + " MB");
        c = Correr("ipconfig.exe", "/flushdns", null, out s);
        Decir(c == 0 ? "    Caché DNS limpia." : "    No se pudo limpiar la caché DNS.");

        Decir("");
        Decir("===== LO QUE REQUIERE TU ATENCIÓN =====");
        foreach (string m in manual) Decir("- " + m);
        if (manual.Count == 0) Decir("Las pruebas anteriores no detectaron nada más.");
        Decir("");
        Decir("===== ALERTAS QUE HABÍA ANTES DE REPARAR =====");
        foreach (Problema p in problemas)
            Decir("- " + (p.Nivel == 3 ? "[URGENTE] " : "[Pronto] ") + p.Origen + ": " + p.Mensaje.Split('\r', '\n')[0]);
        Decir("");
        Decir("Reinicia el equipo para terminar. Los errores antiguos seguirán apareciendo hasta 30 días; fíjate en si hay fechas nuevas.");
    }

    void AnalizarDiscos(List<string> manual)
    {
        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
                foreach (ManagementObject o in b.Get())
                {
                    int salud = Convert.ToInt32(o["HealthStatus"]);
                    Decir("    " + o["FriendlyName"] + ": " + (salud == 0 ? "saludable según Windows" : "revisar (estado " + salud + ")"));
                    if (salud == 1 || salud == 2) manual.Add("El disco " + o["FriendlyName"] + " reporta fallas. Respalda ya y cámbialo. Ningún programa lo repara.");
                }
        }
        catch (Exception e) { Decir("    No se pudo leer la salud: " + e.Message); }
    }

    void AnalizarApagados(List<string> manual)
    {
        try
        {
            EventLogQuery q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]");
            int azules = 0, sinCodigo = 0;
            using (EventLogReader lector = new EventLogReader(q))
            {
                EventRecord r;
                while ((r = lector.ReadEvent()) != null)
                    using (r)
                    {
                        long codigo = r.Properties.Count > 0 ? Convert.ToInt64(r.Properties[0].Value) : 0;
                        if (codigo == 0) sinCodigo++;
                        else { azules++; Decir("    Apagado con pantallazo azul, código 0x" + codigo.ToString("X")); }
                    }
            }
            Decir("    Con pantallazo azul: " + azules + "   Sin código: " + sinCodigo);
            if (azules > 0) manual.Add("Hubo " + azules + " apagados por pantallazo azul. Actualiza controladores y BIOS, y ejecuta el Diagnóstico de memoria (mdsched), que reinicia el equipo.");
            if (sinCodigo > 0) manual.Add("Hubo " + sinCodigo + " apagados sin código: suele ser corte de luz, apagado forzado, batería, cargador o sobrecalentamiento. Revísalo físicamente.");
        }
        catch (Exception e) { Decir("    No se pudo analizar: " + e.Message); }
    }

    // Borra solo archivos de más de 7 días; no sigue enlaces a otras carpetas.
    static long Limpiar(DirectoryInfo carpeta)
    {
        long total = 0;
        try
        {
            if ((carpeta.Attributes & FileAttributes.ReparsePoint) != 0) return 0;
            foreach (FileInfo f in carpeta.GetFiles())
            {
                try
                {
                    if (f.LastWriteTime > DateTime.Now.AddDays(-7) || f.CreationTime > DateTime.Now.AddDays(-7)) continue;
                    long tam = f.Length;
                    f.Delete();
                    total += tam;
                }
                catch { }
            }
            foreach (DirectoryInfo d in carpeta.GetDirectories()) total += Limpiar(d);
        }
        catch { }
        return total;
    }

    BackgroundWorker trabajoVida = new BackgroundWorker();
    Grafico grafico = new Grafico();

    TabPage PaginaVida()
    {
        TabPage pagina = new TabPage("Vida útil");
        grafico.Dock = DockStyle.Fill;
        grafico.AutoScroll = true;
        grafico.Paint += delegate(object s, PaintEventArgs e) { Dibujar(e.Graphics); };
        pagina.Controls.Add(grafico);
        trabajoVida.DoWork += delegate(object s, DoWorkEventArgs a) { a.Result = LeerVida((List<Fila>)a.Argument); };
        trabajoVida.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs a)
        {
            if (a.Error != null) return;
            grafico.Barras = ((List<Indicador>)a.Result).FindAll(x => x.Porcentaje >= 0);
            grafico.AutoScrollMinSize = new Size(0, 70 + grafico.Barras.Count * 74);
            grafico.Invalidate();
        };
        return pagina;
    }

    static Indicador Nueva(List<Indicador> l, string nombre, double porcentaje, string texto)
    {
        Indicador b = new Indicador();
        b.Nombre = nombre;
        b.Porcentaje = porcentaje < 0 ? -1 : Math.Min(100, porcentaje);
        b.Texto = texto;
        l.Add(b);
        return b;
    }

    static List<Indicador> LeerVida(List<Fila> filas)
    {
        List<Indicador> l = new List<Indicador>();

        int baterias = 0;
        foreach (Fila f in filas)
        {
            if (f.Area != "Bateria" || !f.Elemento.StartsWith("Desgaste")) continue;
            baterias++;
            double gasto;
            if (double.TryParse(f.Valor.Replace("%", "").Trim(), out gasto))
                Nueva(l, "Batería: capacidad que conserva", 100 - gasto, "Desgaste medido: " + gasto + " %");
            else Nueva(l, "Batería", -1, f.Valor);
        }
        if (baterias == 0) Nueva(l, "Batería", -1, "No hay datos de batería.");

        try
        {
            string ambito = @"root\Microsoft\Windows\Storage";
            Dictionary<string, ManagementObject> contadores = new Dictionary<string, ManagementObject>();
            try
            {
                using (ManagementObjectSearcher b = new ManagementObjectSearcher(ambito, "SELECT * FROM MSFT_StorageReliabilityCounter"))
                    foreach (ManagementObject o in b.Get()) contadores[o["DeviceId"] + ""] = o;
            }
            catch { }
            using (ManagementObjectSearcher b = new ManagementObjectSearcher(ambito, "SELECT * FROM MSFT_PhysicalDisk"))
                foreach (ManagementObject o in b.Get())
                {
                    ManagementObject c;
                    contadores.TryGetValue(o["DeviceId"] + "", out c);
                    bool ssd = Convert.ToInt32(o["MediaType"]) == 4;
                    string horas = c == null || c["PowerOnHours"] == null ? "" : "  Horas encendido: " + c["PowerOnHours"];
                    string nombre = "Disco " + o["FriendlyName"];
                    if (ssd && c != null && c["Wear"] != null)
                        Nueva(l, nombre + ": vida restante", 100 - Convert.ToDouble(c["Wear"]), "Según el contador del propio disco." + horas);
                    else
                        Nueva(l, nombre, -1, (ssd ? "Este disco no entrega el desgaste a Windows. Consúltalo con CrystalDiskInfo." : "No se puede calcular un porcentaje de vida para este disco.") + horas);
                }
        }
        catch (Exception e) { Nueva(l, "Discos", -1, "No se pudo leer: " + e.Message); }

        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem"))
                foreach (ManagementObject o in b.Get())
                    Soporte(l, o["Caption"] + "", Convert.ToInt32(o["BuildNumber"]));
        }
        catch (Exception e) { Nueva(l, "Windows", -1, "No se pudo leer: " + e.Message); }

        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_BIOS"))
                foreach (ManagementObject o in b.Get())
                {
                    DateTime fecha = ManagementDateTimeConverter.ToDateTime(o["ReleaseDate"] + "");
                    Nueva(l, "Antigüedad de referencia del equipo", -1, "BIOS de " + fecha.ToString("yyyy-MM") + ". Si se actualizó el BIOS, el equipo es más antiguo.");
                }
        }
        catch { Nueva(l, "Antigüedad del equipo", -1, "No disponible."); }

        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem"))
                foreach (ManagementObject o in b.Get())
                    Nueva(l, "Instalación de Windows", -1, "Instalado o actualizado el " + ManagementDateTimeConverter.ToDateTime(o["InstallDate"] + "").ToString("yyyy-MM-dd") + ". No es la fecha de compra.").Etiqueta = "Referencia";
        }
        catch { }

        int hardware = -1;
        try
        {
            EventLogQuery q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]");
            using (EventLogReader lector = new EventLogReader(q))
            {
                EventRecord r;
                int n = 0;
                while ((r = lector.ReadEvent()) != null) { n++; r.Dispose(); }
                hardware = n;
            }
        }
        catch { }
        string errores = hardware < 0 ? "No se pudieron leer los errores de hardware."
            : "Errores de hardware del equipo (WHEA) en 30 días: " + hardware + ". No mide desgaste.";

        Componente(l, filas, "Procesador", "Procesador", "Modelo", errores);
        Componente(l, filas, "Memoria", "Memoria RAM", "Módulo", errores);
        Componente(l, filas, "Placa base", "Equipo", "Placa base", errores);
        Componente(l, filas, "Gráfica", "Grafica", "", errores);
        return l;
    }

    static void Componente(List<Indicador> l, List<Fila> filas, string nombre, string area, string elemento, string errores)
    {
        List<string> datos = new List<string>();
        bool falla = false;
        foreach (Fila f in filas)
        {
            if (f.Area != area || !f.Elemento.StartsWith(elemento)) continue;
            if (area == "Grafica") datos.Add(f.Elemento);
            else datos.Add(f.Valor);
            if (f.Estado == "REVISAR") falla = true;
        }
        string detalle = datos.Count == 0 ? "Sin información" : string.Join("  +  ", datos.ToArray());
        Nueva(l, nombre + ": " + detalle, -1, errores).Etiqueta = falla ? "Revisar" : "Informativo";
    }

    // Fechas de Windows 11 Home y Pro (Microsoft Lifecycle, consultado en diciembre de 2026).
    static void Soporte(List<Indicador> l, string nombre, int build)
    {
        string titulo = "Soporte de " + nombre.Replace("Microsoft ", "");
        if (nombre.Contains("Enterprise") || nombre.Contains("Education") || nombre.Contains("LTSC") || nombre.Contains("Server"))
        {
            Nueva(l, titulo, -1, "Esta edición tiene otras fechas. Consulta Microsoft Lifecycle.");
            return;
        }
        DateTime fin = DateTime.MinValue;
        if (build == 22000) fin = new DateTime(2023, 10, 10);
        else if (build == 22621) fin = new DateTime(2024, 10, 8);
        else if (build == 22631) fin = new DateTime(2025, 11, 11);
        else if (build == 26100) fin = new DateTime(2026, 10, 13);
        else if (build == 26200) fin = new DateTime(2027, 10, 12);
        else if (build == 28000) fin = new DateTime(2028, 3, 14);
        else if (build == 26300) fin = new DateTime(2028, 10, 10);
        else if (build >= 10240 && build <= 19045)
        {
            Nueva(l, titulo, 0, "El soporte normal terminó el 2025-10-14. Solo con el programa ESU hay parches, hasta 2027-10-12.");
            return;
        }
        if (fin == DateTime.MinValue) { Nueva(l, titulo, -1, "Versión no incluida en la tabla (compilación " + build + ")."); return; }
        double dias = (fin - DateTime.Today).TotalDays;
        Nueva(l, titulo, Math.Max(0, Math.Round(dias * 100 / 730)), dias < 0
            ? "Esta versión dejó de tener soporte el " + fin.ToString("yyyy-MM-dd") + ". Actualiza Windows."
            : "Quedan " + dias + " días (hasta " + fin.ToString("yyyy-MM-dd") + "). La barra compara con 2 años.");
    }

    void Dibujar(Graphics g)
    {
        g.TranslateTransform(0, grafico.AutoScrollPosition.Y);
        int ancho = Math.Max(300, grafico.ClientSize.Width - 190);
        using (Font negrita = new Font("Segoe UI Semibold", 11))
        using (Brush fondo = new SolidBrush(Color.Gainsboro))
        {
            g.DrawString("Verde: 70 % o más   |   Amarillo: 40 a 69 %   |   Rojo: menos de 40 %", Font, Brushes.DimGray, 20, 14);
            int y = 52;
            foreach (Indicador b in grafico.Barras)
            {
                g.DrawString(b.Nombre, negrita, Brushes.Black, 20, y);
                g.FillRectangle(fondo, 22, y + 24, ancho, 20);
                if (b.Porcentaje >= 0)
                {
                    Color color = b.Porcentaje >= 70 ? Color.ForestGreen : b.Porcentaje >= 40 ? Color.Goldenrod : Color.Firebrick;
                    using (Brush relleno = new SolidBrush(color))
                        g.FillRectangle(relleno, 22, y + 24, (float)(ancho * b.Porcentaje / 100), 20);
                }
                g.DrawString(b.Porcentaje < 0 ? (b.Etiqueta ?? "Sin dato") : Math.Round(b.Porcentaje) + " %", negrita, Brushes.Black, ancho + 30, y + 23);
                g.DrawString(b.Texto, Font, Brushes.DimGray, 20, y + 47);
                y += 74;
            }
        }
    }

    ListView informacion = new ListView();
    BackgroundWorker trabajoInfo = new BackgroundWorker();
    Button releerInfo = new Button();

    TabPage PaginaInfo()
    {
        TabPage pagina = new TabPage("Información del equipo");
        Preparar(informacion, new string[] { "Característica:320", "Detalle:650" });
        releerInfo.Text = "Actualizar información";
        releerInfo.AutoSize = true;
        releerInfo.Click += delegate { MostrarInfo(); };
        pagina.Controls.Add(informacion);
        pagina.Controls.Add(Barra(releerInfo));
        trabajoInfo.DoWork += delegate(object s, DoWorkEventArgs a) { a.Result = LeerInfo(); };
        trabajoInfo.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs a)
        {
            releerInfo.Enabled = true;
            if (a.Error != null) { MessageBox.Show("No se pudo leer la información: " + a.Error.Message); return; }
            informacion.BeginUpdate();
            informacion.Items.Clear();
            informacion.Groups.Clear();
            Dictionary<string, ListViewGroup> grupos = new Dictionary<string, ListViewGroup>();
            foreach (string[] d in (List<string[]>)a.Result)
            {
                ListViewGroup grupo;
                if (!grupos.TryGetValue(d[0], out grupo))
                {
                    grupo = new ListViewGroup(d[0]);
                    grupos.Add(d[0], grupo);
                    informacion.Groups.Add(grupo);
                }
                ListViewItem item = new ListViewItem(new string[] { d[1], d[2] }, grupo);
                item.ToolTipText = d[1] + ": " + d[2];
                informacion.Items.Add(item);
            }
            informacion.EndUpdate();
        };
        return pagina;
    }

    void MostrarInfo()
    {
        if (trabajoInfo.IsBusy) return;
        releerInfo.Enabled = false;
        trabajoInfo.RunWorkerAsync();
    }

    static void Dato(List<string[]> l, string grupo, string nombre, object valor)
    {
        string texto = Convert.ToString(valor).Trim();
        l.Add(new string[] { grupo, nombre, texto == "" ? "No informado" : texto });
    }

    static void Cada(List<string[]> l, string grupo, string consulta, Action<ManagementObject> accion)
    {
        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher(consulta))
                foreach (ManagementObject o in b.Get()) accion(o);
        }
        catch (Exception e) { Dato(l, grupo, "No se pudo leer", e.Message); }
    }

    static string Fecha(object valor)
    {
        try { return ManagementDateTimeConverter.ToDateTime(Convert.ToString(valor)).ToString("yyyy-MM-dd"); }
        catch { return ""; }
    }

    // AdapterRAM se queda corto en tarjetas de mas de 4 GB; el registro guarda el valor completo.
    static double MemoriaGrafica(string nombre)
    {
        try
        {
            using (Microsoft.Win32.RegistryKey clase = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                foreach (string sub in clase.GetSubKeyNames())
                {
                    if (!sub.StartsWith("0")) continue;
                    using (Microsoft.Win32.RegistryKey k = clase.OpenSubKey(sub))
                    {
                        if (Convert.ToString(k.GetValue("DriverDesc")) != nombre) continue;
                        object v = k.GetValue("HardwareInformation.qwMemorySize");
                        if (v != null) return Convert.ToInt64(v);
                    }
                }
        }
        catch { }
        return 0;
    }

    static List<string[]> LeerInfo()
    {
        List<string[]> l = new List<string[]>();

        string g = "Equipo y Windows";
        Cada(l, g, "SELECT * FROM Win32_ComputerSystem", o => Dato(l, g, "Fabricante y modelo", o["Manufacturer"] + " " + o["Model"]));
        Cada(l, g, "SELECT * FROM Win32_OperatingSystem", o =>
        {
            Dato(l, g, "Sistema operativo", o["Caption"] + " " + o["OSArchitecture"] + " (compilación " + o["BuildNumber"] + ")");
            Dato(l, g, "Fecha de instalación de Windows", Fecha(o["InstallDate"]));
        });
        Cada(l, g, "SELECT * FROM Win32_BIOS", o =>
        {
            Dato(l, g, "Número de serie", o["SerialNumber"]);
            Dato(l, g, "BIOS / UEFI", o["SMBIOSBIOSVersion"] + "  del " + Fecha(o["ReleaseDate"]));
        });

        Cada(l, "Procesador", "SELECT * FROM Win32_Processor", o =>
        {
            Dato(l, "Procesador", "Modelo", o["Name"]);
            Dato(l, "Procesador", "Núcleos / hilos", o["NumberOfCores"] + " / " + o["NumberOfLogicalProcessors"]);
            Dato(l, "Procesador", "Velocidad máxima informada", o["MaxClockSpeed"] + " MHz");
            Dato(l, "Procesador", "Caché L2 / L3", o["L2CacheSize"] + " KB / " + o["L3CacheSize"] + " KB");
            Dato(l, "Procesador", "Zócalo", o["SocketDesignation"]);
        });

        g = "Memoria RAM";
        int modulos = 0;
        double total = 0;
        Cada(l, g, "SELECT * FROM Win32_PhysicalMemory", o =>
        {
            modulos++;
            total += Convert.ToDouble(o["Capacity"]);
            int t = o["SMBIOSMemoryType"] == null ? 0 : Convert.ToInt32(o["SMBIOSMemoryType"]);
            string tipo = t == 24 ? "DDR3" : t == 26 ? "DDR4" : t == 34 ? "DDR5" : t == 30 ? "LPDDR4" : t == 35 ? "LPDDR5" : "tipo no informado";
            Dato(l, g, "Módulo " + modulos + " (" + o["DeviceLocator"] + ")",
                GB(o["Capacity"]) + " GB " + tipo + ", funciona a " + o["ConfiguredClockSpeed"] + " MT/s (nominal " + o["Speed"] + "), " + o["Manufacturer"] + " " + o["PartNumber"]);
        });
        Dato(l, g, "Total instalado", GB(total) + " GB en " + modulos + " módulo(s)");
        Cada(l, g, "SELECT * FROM Win32_PhysicalMemoryArray", o => Dato(l, g, "Ranuras que informa la placa", o["MemoryDevices"]));

        Cada(l, "Placa base", "SELECT * FROM Win32_BaseBoard", o =>
        {
            Dato(l, "Placa base", "Fabricante", o["Manufacturer"]);
            Dato(l, "Placa base", "Referencia", o["Product"]);
            Dato(l, "Placa base", "Versión", o["Version"]);
            Dato(l, "Placa base", "Número de serie", o["SerialNumber"]);
        });

        g = "Tarjeta gráfica";
        Cada(l, g, "SELECT * FROM Win32_VideoController", o =>
        {
            string nombre = o["Name"] + "";
            Dato(l, g, "Modelo", nombre);
            double bytes = MemoriaGrafica(nombre);
            if (bytes == 0 && o["AdapterRAM"] != null) bytes = Convert.ToDouble(o["AdapterRAM"]);
            Dato(l, g, "Memoria de video", bytes > 0 ? GB(bytes) + " GB (las integradas además comparten RAM)" : "");
            Dato(l, g, "Resolución y frecuencia de pantalla", o["CurrentHorizontalResolution"] == null ? "Sin pantalla activa"
                : o["CurrentHorizontalResolution"] + " x " + o["CurrentVerticalResolution"] + " a " + o["CurrentRefreshRate"] + " Hz");
            Dato(l, g, "Controlador", o["DriverVersion"] + "  del " + Fecha(o["DriverDate"]));
        });
        string salida;
        List<string[]> velocidades = new List<string[]>();
        try { velocidades = Gpu.Leer(); }
        catch (Exception e) { Dato(l, g, "Lectura de velocidad", "No disponible: " + e.Message); }
        foreach (string[] v in velocidades) Dato(l, g, v[0], v[1]);

        bool hayChip = velocidades.Exists(v => v[0].StartsWith("Velocidad del chip"));
        string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(smi) && Correr(smi, "--query-gpu=name,clocks.current.graphics,clocks.max.graphics --format=csv,noheader", null, out salida) == 0)
            Dato(l, g, "Velocidad NVIDIA (actual, máxima)", salida);
        else if (!hayChip)
            Dato(l, g, "Velocidad del chip gráfico", "El controlador de esta gráfica no se la informa a Windows.");

        g = "Almacenamiento";
        Cada(l, g, "SELECT * FROM Win32_DiskDrive", o => Dato(l, g, o["Model"] + "", o["Size"] == null ? "" : GB(o["Size"]) + " GB, " + o["InterfaceType"]));

        g = "Sonido";
        Cada(l, g, "SELECT * FROM Win32_SoundDevice", o => Dato(l, g, "Tarjeta de sonido", o["Name"] + "  (" + o["Manufacturer"] + ", estado " + o["Status"] + ")"));
        Cada(l, g, "SELECT * FROM Win32_PnPEntity WHERE PNPClass='AudioEndpoint'", o => Dato(l, g, "Entrada o salida de audio", o["Name"]));

        g = "Red y Wi-Fi";
        try
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 && n.NetworkInterfaceType != NetworkInterfaceType.Ethernet) continue;
                string estado = n.OperationalStatus == OperationalStatus.Up ? "Conectado, enlace de " + Math.Round(n.Speed / 1000000.0) + " Mbps" : "Sin conexión";
                Dato(l, g, n.Name + " - " + n.Description, estado);
            }
        }
        catch (Exception e) { Dato(l, g, "Adaptadores", e.Message); }

        g = "Detalle de la conexión Wi-Fi";
        Encoding oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        Correr("netsh.exe", "wlan show interfaces", oem, out salida);
        bool hayRed = false;
        foreach (string linea in salida.Split('\r', '\n'))
        {
            int i = linea.IndexOf(" : ");
            if (i < 0) continue;
            string clave = linea.Substring(0, i).Trim();
            if (clave.Contains("GUID") || clave.Contains("BSSID")) continue;
            if (clave == "SSID") hayRed = true;
            Dato(l, g, clave, linea.Substring(i + 3));
        }
        if (!hayRed) Dato(l, g, "Aviso", "No hay Wi-Fi conectado, el equipo no tiene Wi-Fi o Windows lo bloquea: activa Configuración > Privacidad y seguridad > Ubicación.");
        return l;
    }

    static string Pasos(params string[] pasos)
    {
        return "- " + string.Join("\r\n- ", pasos);
    }

    static string AyudaEvento(string origen, int id)
    {
        string o = origen.ToLowerInvariant();
        if (o.Contains("kernel-power") && id == 41 || o == "eventlog" && id == 6008)
            return "El equipo se apagó o reinició sin cerrar Windows. El evento no dice la causa.\r\n" + Pasos(
                "Anota las horas: ¿hubo corte de luz o mantuviste presionado el botón de encendido?",
                "Busca en esta lista errores a la misma hora (pantallazo azul, disco, WHEA).",
                "Revisa cargador, batería, toma, regulador o UPS.",
                "Mide temperaturas con HWiNFO y limpia ventiladores si hay sobrecalentamiento.",
                "Actualiza BIOS y controladores desde la web del fabricante.");
        if (o.Contains("wer-systemerrorreporting") || o.Contains("bugcheck"))
            return "Pantallazo azul.\r\n" + Pasos("Anota el código que aparece en el mensaje (bugcheck) y búscalo en la documentación de Microsoft.",
                "Deshaz cambios recientes de controladores o programas.", "Ejecuta el Diagnóstico de memoria de Windows.",
                "Como administrador: sfc /scannow y DISM /Online /Cleanup-Image /RestoreHealth.");
        if (o == "disk" || o.Contains("ntfs") || o.Contains("stor"))
            return "Posible problema de disco, cable o sistema de archivos.\r\n" + Pasos("Respalda tus datos primero.",
                "Revisa la salud SMART con CrystalDiskInfo o la herramienta del fabricante.",
                "Ejecuta chkdsk C: /scan como administrador (cambia la letra si es otra unidad).",
                "Si se repite, planea cambiar el disco.");
        if (o.Contains("whea"))
            return "Windows detectó un error de hardware.\r\n" + Pasos("Quita el overclock si lo hay.", "Revisa temperaturas.",
                "Actualiza BIOS y controladores de chipset.", "Prueba la memoria. Si continúa, lleva el equipo a servicio técnico.");
        if (o.Contains("service control manager"))
            return "Un servicio falló o no inició.\r\n" + Pasos("Identifica el servicio en el mensaje.", "Reinicia el equipo y mira si se repite.",
                "Actualiza o reinstala el programa dueño del servicio.", "Si es de Windows, usa sfc /scannow.");
        if (o == "application error" || o == "application hang" || o == ".net runtime")
            return "Un programa se cerró o dejó de responder.\r\n" + Pasos("Identifica el programa en el mensaje.",
                "Actualízalo, repáralo o reinstálalo.", "Si fallan muchos programas distintos, prueba memoria y disco.");
        if (o.Contains("distributedcom") && id == 10016)
            return "Aviso de permisos muy común. Normalmente no requiere acción si no notas fallas. No cambies permisos del registro por este aviso.";
        if (o.Contains("windowsupdateclient"))
            return "Falló una actualización.\r\n" + Pasos("Verifica internet y espacio libre.", "Ejecuta el Solucionador de problemas de Windows Update.", "Usa DISM y luego sfc.");
        if (o.Contains("dns") || o.Contains("dhcp") || o.Contains("tcpip"))
            return "Problema de red.\r\n" + Pasos("Reinicia router y equipo.", "Revisa cable o Wi-Fi.", "Ejecuta ipconfig /flushdns.", "Actualiza el controlador de red.");
        if (o == "display" || o.StartsWith("nvlddmkm") || o.StartsWith("amdkmdag") || o.StartsWith("igfx"))
            return "Falla del controlador gráfico.\r\n" + Pasos("Instala el controlador del fabricante del equipo o de la tarjeta.", "Revisa temperaturas.");
        return "No tengo una guía específica para este evento.\r\n" + Pasos("Lee el mensaje completo para identificar el programa o dispositivo.",
            "Fíjate cuántas veces y cuándo ocurre, y si coincide con una falla que notes.",
            "Busca en la web el origen y el ID del evento, preferiblemente en Microsoft o el fabricante.",
            "No todo evento de error significa que algo esté dañado.");
    }

    static string AyudaEstado(Fila f)
    {
        if (f.Estado == "Sin dato") return "No se pudo leer este dato.\r\n" + Pasos("Ejecuta el programa como administrador.", "Puede que el equipo no entregue esa información.");
        if (f.Area == "Memoria RAM") return Pasos("Cierra programas que consuman mucho (Administrador de tareas).", "Reduce programas de inicio.", "Si ocurre siempre, evalúa ampliar la RAM.");
        if (f.Area == "Procesador") return Pasos("Un pico corto es normal.", "Si se mantiene, identifica el proceso en el Administrador de tareas.", "Analiza con el antivirus.");
        if (f.Area == "Disco") return Pasos("Respalda tus datos ya.", "Confirma con CrystalDiskInfo o la herramienta del fabricante.", "Planea cambiar el disco.");
        if (f.Area == "Espacio") return Pasos("Usa Configuración > Sistema > Almacenamiento.", "Desinstala lo que no uses y mueve archivos grandes.");
        if (f.Area == "Bateria") return Pasos("Genera el informe con powercfg /batteryreport.", "Consulta la garantía. Si la autonomía es mala, cambia la batería.", "Si está hinchada, deja de usar el equipo y llévalo a servicio.");
        if (f.Area == "Dispositivos" || f.Area == "Grafica") return "Código 22: dispositivo deshabilitado. Código 28: falta el controlador. Códigos 10, 31 o 43: falla del controlador o del dispositivo.\r\n" + Pasos("Abre el Administrador de dispositivos.", "Instala el controlador desde Windows Update o el fabricante.", "Prueba desinstalar el dispositivo y reiniciar.");
        if (f.Area == "Seguridad") return Pasos("Abre Seguridad de Windows y verifica que la protección esté activa.");
        if (f.Area == "Red") return Pasos("Revisa cable o Wi-Fi y reinicia el router.", "Ejecuta ipconfig /all y ping.", "Algunos routers no responden ping aunque haya conexión.");
        if (f.Elemento.StartsWith("Pantallazos")) return AyudaEvento("Microsoft-Windows-WER-SystemErrorReporting", 1001);
        if (f.Elemento.StartsWith("Apagados")) return AyudaEvento("Microsoft-Windows-Kernel-Power", 41);
        if (f.Elemento.StartsWith("Activación")) return Pasos("Abre Configuración > Sistema > Activación y usa el solucionador.", "Verifica que la licencia sea válida.");
        return Pasos("Revisa el valor mostrado y busca el detalle en el Visor de eventos.");
    }

    // Consultas lentas o que cambian poco: como maximo una vez por hora.
    static List<Fila> Lentos()
    {
        if (lentos != null && (DateTime.Now - leidoLentos).TotalMinutes < 60) return lentos;
        List<Fila> l = new List<Fila>();
        string cim = @"root\cimv2";

        Consultar(l, "Equipo", cim, "SELECT * FROM Win32_BIOS", o =>
        {
            Agregar(l, "Equipo", "Serial", o["SerialNumber"] + "", "Info");
            Agregar(l, "Equipo", "Versión BIOS/UEFI", o["SMBIOSBIOSVersion"] + "", "Info");
        });
        Consultar(l, "Equipo", cim, "SELECT * FROM Win32_BaseBoard", o =>
            Agregar(l, "Equipo", "Placa base", o["Manufacturer"] + " " + o["Product"], "Info"));
        Consultar(l, "Memoria RAM", cim, "SELECT * FROM Win32_PhysicalMemory", o =>
            Agregar(l, "Memoria RAM", "Módulo en " + o["DeviceLocator"], GB(o["Capacity"]) + " GB, " + o["Speed"] + " MHz", "Info"));
        Consultar(l, "Software", cim, "SELECT * FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL", o =>
        {
            bool activo = Convert.ToInt32(o["LicenseStatus"]) == 1;
            Agregar(l, "Software", "Activación de Windows", activo ? "Activado" : "No activado", activo ? "OK" : "REVISAR");
        });
        int inicio = 0;
        if (Consultar(l, "Software", cim, "SELECT * FROM Win32_StartupCommand", o => inicio++) >= 0)
            Agregar(l, "Software", "Programas de inicio", inicio + "", "Info");

        Eventos(l, "Pantallazos azules (30 días)", "Microsoft-Windows-WER-SystemErrorReporting", 1001);
        Eventos(l, "Apagados inesperados (30 días)", "Microsoft-Windows-Kernel-Power", 41);

        lentos = l;
        leidoLentos = DateTime.Now;
        return l;
    }

    static void Eventos(List<Fila> l, string nombre, string origen, int id)
    {
        try
        {
            string filtro = "*[System[Provider[@Name='" + origen + "'] and (EventID=" + id + ") and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
            int n = 0;
            using (EventLogReader lector = new EventLogReader(new EventLogQuery("System", PathType.LogName, filtro)))
            {
                EventRecord r;
                while ((r = lector.ReadEvent()) != null) { n++; r.Dispose(); }
            }
            Agregar(l, "Software", nombre, n + "", n > 0 ? "REVISAR" : "OK");
        }
        catch (Exception e) { Agregar(l, "Software", nombre, e.Message, "Sin dato"); }
    }

    static void RevisarRed(List<Fila> l)
    {
        try
        {
            System.Net.Dns.GetHostEntry("www.microsoft.com");
            Agregar(l, "Red", "Resolución DNS", "Responde", "OK");
        }
        catch (Exception e) { Agregar(l, "Red", "Resolución DNS", e.Message, "REVISAR"); }

        foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (GatewayIPAddressInformation g in n.GetIPProperties().GatewayAddresses)
            {
                if (g.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || g.Address.ToString() == "0.0.0.0") continue;
                try
                {
                    using (Ping ping = new Ping())
                    {
                        PingReply r = ping.Send(g.Address, 2000);
                        bool ok = r.Status == IPStatus.Success;
                        Agregar(l, "Red", "Ping a la puerta de enlace " + g.Address, ok ? r.RoundtripTime + " ms" : "Sin respuesta", ok ? "OK" : "REVISAR");
                    }
                }
                catch (Exception e) { Agregar(l, "Red", "Ping", e.Message, "Sin dato"); }
            }
        }
    }

    static string RutaHistorial()
    {
        string ruta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "historial_" + Environment.MachineName + ".csv");
        try
        {
            using (File.Open(ruta, FileMode.Append)) { }
            return ruta;
        }
        catch (UnauthorizedAccessException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "historial_" + Environment.MachineName + ".csv");
        }
        catch (IOException) { return ruta; }
    }

    static string Celda(string texto)
    {
        return "\"" + texto.Replace("\"", "\"\"") + "\"";
    }

    string GuardarHistorial(List<Fila> filas, int alertas, int sinDato)
    {
        string cpu = "", ram = "", carga = "", gasto = "", libre = "", detalle = "";
        foreach (Fila f in filas)
        {
            if (f.Area == "Procesador" && f.Elemento == "Uso actual") cpu = f.Valor;
            if (f.Area == "Memoria RAM") ram = f.Valor;
            if (f.Area == "Bateria" && f.Elemento.StartsWith("Carga")) carga += f.Valor + " ";
            if (f.Area == "Bateria" && f.Elemento.StartsWith("Desgaste")) gasto += f.Valor + " ";
            if (f.Area == "Espacio") libre += f.Elemento + ": " + f.Valor + " ";
            if (f.Estado == "REVISAR") detalle += f.Area + " - " + f.Elemento + ": " + f.Valor + " / ";
        }
        string sep = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
        string[] datos = { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), cpu, ram, carga, gasto, libre, alertas.ToString(), sinDato.ToString(), detalle };
        for (int i = 0; i < datos.Length; i++) datos[i] = Celda(datos[i]);
        pendientes.Add(string.Join(sep, datos));
        try
        {
            bool nuevo = !File.Exists(historial) || new FileInfo(historial).Length == 0;
            List<string> lineas = new List<string>();
            if (nuevo) lineas.Add(string.Join(sep, new string[] { "Fecha", "CPU", "RAM", "Carga bateria", "Desgaste bateria", "Espacio libre", "Por revisar", "Sin dato", "Detalle" }));
            lineas.AddRange(pendientes);
            File.AppendAllText(historial, string.Join("\r\n", lineas.ToArray()) + "\r\n", new UTF8Encoding(nuevo));
            pendientes.Clear();
            return "Historial guardado";
        }
        catch (Exception ex) { return "Historial pendiente: " + ex.Message; }
    }

    // El desgaste cambia muy lento: se consulta como maximo una vez por hora.
    static List<Fila> Desgaste()
    {
        if (desgaste != null && (DateTime.Now - leidoDesgaste).TotalMinutes < 60) return desgaste;
        List<Fila> l = new List<Fila>();
        string xml = Path.Combine(Path.GetTempPath(), "bateria_" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            ProcessStartInfo info = new ProcessStartInfo("powercfg.exe", "/batteryreport /xml /output \"" + xml + "\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            using (Process p = Process.Start(info))
            {
                if (!p.WaitForExit(20000)) { p.Kill(); throw new Exception("powercfg no respondio"); }
            }
            XmlDocument doc = new XmlDocument();
            doc.Load(xml);
            int n = 0;
            foreach (XmlNode b in doc.GetElementsByTagName("Battery"))
            {
                double diseno = 0, actual = 0;
                foreach (XmlNode h in b.ChildNodes)
                {
                    if (h.LocalName == "DesignCapacity") double.TryParse(h.InnerText, out diseno);
                    if (h.LocalName == "FullChargeCapacity") double.TryParse(h.InnerText, out actual);
                }
                n++;
                if (diseno <= 0 || actual <= 0)
                {
                    Agregar(l, "Bateria", "Desgaste " + n, "El equipo no informa la capacidad", "Sin dato");
                    continue;
                }
                double pct = Math.Max(0, Math.Round((1 - actual / diseno) * 100, 1));
                Agregar(l, "Bateria", "Desgaste " + n, pct + " %", pct >= 30 ? "REVISAR" : "OK");
                Agregar(l, "Bateria", "Capacidad " + n, actual + " de " + diseno + " mWh de fabrica", "Info");
            }
        }
        catch (Exception e) { Agregar(l, "Bateria", "Desgaste", "No se pudo medir: " + e.Message, "Sin dato"); }
        finally { try { File.Delete(xml); } catch { } }
        desgaste = l;
        leidoDesgaste = DateTime.Now;
        return l;
    }

    static void Agregar(List<Fila> l, string area, string elemento, string valor, string estado)
    {
        Fila f = new Fila();
        f.Area = area; f.Elemento = elemento; f.Valor = valor; f.Estado = estado;
        l.Add(f);
    }

    static int Consultar(List<Fila> l, string area, string espacio, string consulta, Action<ManagementObject> accion)
    {
        int n = 0;
        try
        {
            using (ManagementObjectSearcher b = new ManagementObjectSearcher(espacio, consulta))
                foreach (ManagementObject o in b.Get()) { accion(o); n++; }
        }
        catch (Exception e)
        {
            Agregar(l, area, "No se pudo leer", e.Message, "Sin dato");
            return -1;
        }
        return n;
    }

    static double GB(object bytes)
    {
        return Math.Round(Convert.ToDouble(bytes) / 1073741824.0, 1);
    }

    static List<Fila> Recoger()
    {
        List<Fila> l = new List<Fila>();
        string cim = @"root\cimv2";

        Consultar(l, "Equipo", cim, "SELECT * FROM Win32_ComputerSystem", o =>
            Agregar(l, "Equipo", "Modelo", o["Manufacturer"] + " " + o["Model"], "Info"));
        Consultar(l, "Sistema", cim, "SELECT * FROM Win32_OperatingSystem", o =>
        {
            Agregar(l, "Sistema", "Windows", o["Caption"] + " " + o["OSArchitecture"], "Info");
            TimeSpan t = DateTime.Now - ManagementDateTimeConverter.ToDateTime(o["LastBootUpTime"].ToString());
            Agregar(l, "Sistema", "Encendido hace", t.Days + " dias, " + t.Hours + " h, " + t.Minutes + " min", "Info");
            double total = Convert.ToDouble(o["TotalVisibleMemorySize"]);
            double libre = Convert.ToDouble(o["FreePhysicalMemory"]);
            double uso = Math.Round((total - libre) * 100 / total);
            Agregar(l, "Memoria RAM", "Uso", uso + " % de " + Math.Round(total / 1048576, 1) + " GB", uso >= 90 ? "REVISAR" : "OK");
        });

        Consultar(l, "Procesador", cim, "SELECT * FROM Win32_Processor", o =>
            Agregar(l, "Procesador", "Modelo", o["Name"] + " (" + o["NumberOfCores"] + " nucleos)", "Info"));
        Consultar(l, "Procesador", cim, "SELECT * FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'", o =>
        {
            int uso = Convert.ToInt32(o["PercentProcessorTime"]);
            Agregar(l, "Procesador", "Uso actual", uso + " %", uso >= 90 ? "REVISAR" : "OK");
        });

        Consultar(l, "Disco", @"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk", o =>
        {
            int salud = Convert.ToInt32(o["HealthStatus"]);
            string texto = salud == 0 ? "Saludable" : salud == 1 ? "Advertencia" : salud == 2 ? "Dañado" : "Desconocida";
            string estado = salud == 0 ? "OK" : (salud == 1 || salud == 2) ? "REVISAR" : "Sin dato";
            Agregar(l, "Disco", o["FriendlyName"] + " (" + GB(o["Size"]) + " GB)", "Salud segun Windows: " + texto, estado);
        });

        foreach (DriveInfo d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                double pct = Math.Round(d.AvailableFreeSpace * 100.0 / d.TotalSize);
                Agregar(l, "Espacio", "Unidad " + d.Name, GB(d.AvailableFreeSpace) + " GB libres (" + pct + " %)", pct < 10 ? "REVISAR" : "OK");
            }
            catch (Exception e) { Agregar(l, "Espacio", "Unidad " + d.Name, e.Message, "Sin dato"); }
        }

        Consultar(l, "Grafica", cim, "SELECT * FROM Win32_VideoController", o =>
            Agregar(l, "Grafica", o["Name"] + "", "Controlador " + o["DriverVersion"], o["Status"] + "" == "OK" ? "OK" : "REVISAR"));

        int baterias = Consultar(l, "Bateria", cim, "SELECT * FROM Win32_Battery", o =>
        {
            int carga = Convert.ToInt32(o["EstimatedChargeRemaining"]);
            Agregar(l, "Bateria", "Carga actual", carga + " %", "Info");
        });
        if (baterias == 0) Agregar(l, "Bateria", "Bateria", "No se detecta", "Info");
        else l.AddRange(Desgaste());

        int fallas = Consultar(l, "Dispositivos", cim, "SELECT * FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0", o =>
            Agregar(l, "Dispositivos", o["Name"] + "", "Codigo de error " + o["ConfigManagerErrorCode"], "REVISAR"));
        if (fallas == 0) Agregar(l, "Dispositivos", "Controladores", "Windows no reporta errores", "OK");

        int antivirus = Consultar(l, "Seguridad", @"root\SecurityCenter2", "SELECT * FROM AntiVirusProduct", o =>
            Agregar(l, "Seguridad", "Antivirus registrado", o["displayName"] + "", "Info"));
        if (antivirus == 0) Agregar(l, "Seguridad", "Antivirus", "Windows no informa ninguno", "REVISAR");

        int redes = 0;
        foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            Agregar(l, "Red", n.Name, n.Description, "Info");
            redes++;
        }
        if (redes == 0) Agregar(l, "Red", "Adaptadores", "Ninguno conectado", "REVISAR");

        RevisarRed(l);
        l.AddRange(Lentos());

        return l;
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new Ventana());
    }
}
