// Ventana de LUAW en la barra del simulador (ADR-235). El simulador destruye esta página al cerrar la ventana, así que no guarda
// nada: al abrirla pide otra vez la pantalla a LUAW.
class LuawPanel extends TemplateElement {
  connectedCallback() {
    if (super.connectedCallback)
      super.connectedCallback();
    if (!this.host)
      this.host = new LuawHost(this.querySelector("#LuawContent"), "panel=1", false, () => this.close());
  }

  close() {
    const frame = this.querySelector("ingame-ui");
    if (frame && typeof frame.closePanel === "function")
      frame.closePanel();
    else
      console.log("LUAW: este simulador no deja cerrar la ventana desde aquí");
  }
}

window.customElements.define("luaw-panel", LuawPanel);
checkAutoload();
