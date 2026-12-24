// App de LUAW para la EFB de MSFS 2024 (ADR-233/234). Es solo el marco: la pantalla la sirve LUAW desde este PC, así la app de la
// EFB y LUAW siempre son de la misma versión.
const BASE = "coui://html_ui/efb_ui/efb_apps/LuawApp";

class LuawView extends AppView {
  constructor(props) {
    super(props);
    this.root = FSComponent.createRef();
  }

  render() {
    return FSComponent.buildComponent("div", { ref: this.root, class: "luaw-app luaw-efb" });
  }

  onAfterRender(node) {
    super.onAfterRender(node);
    this.host = new LuawHost(this.root.instance, "", true);
  }

  onPause() { if (this.host) this.host.pause(); }

  onResume() { if (this.host) this.host.resume(); }

  destroy() {
    if (this.host)
      this.host.destroy();
    super.destroy();
  }
}

// COLD y SLEEP (los de la API): no carga nada hasta abrirla y al salir queda dormida.
class LuawApp extends App {
  get name() { return "LUAW"; }
  get icon() { return `${BASE}/icon.svg`; }
  async install() { Efb.loadCss(`${BASE}/LuawApp.css`); }
  render() { return FSComponent.buildComponent(LuawView, { bus: this.bus }); }
}

Efb.use(LuawApp);
