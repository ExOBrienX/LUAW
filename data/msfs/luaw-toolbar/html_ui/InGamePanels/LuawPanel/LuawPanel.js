// Lo que comparten la app de la EFB y la ventana de la barra (ADR-234/235): un marco con la pantalla que sirve LUAW en este PC,
// el aviso de espera si no está abierto y el paso de las teclas del simulador. ES2017: el navegador del juego no entiende más.
class LuawHost {
  // query: lo que se agrega a la dirección ("panel=1" en la barra). isEfb: a quién le pide las teclas el simulador.
  // onClose: cierra la ventana (solo la barra; la EFB tiene su propio botón de inicio).
  constructor(root, query, isEfb, onClose) {
    this.root = root;
    this.query = query;
    this.isEfb = isEfb;
    this.onClose = onClose;
    this.port = 0;
    this.tries = 0;
    this.ready = false;
    this.focused = false;
    this.frame = null;
    this.onMessage = (e) => this.message(e);
    this.onOsText = (text) => this.toFrame({ luaw: "text", value: String(text) });
    this.onOutside = () => this.blurField();
    const es = (navigator.language || "").toLowerCase().indexOf("es") === 0;
    this.waitText = es ? "Abre LUAW en este PC y activa Configuración > Segunda pantalla." : "Open LUAW on this PC and turn on Settings > Second screen.";
    this.wait = this.box("luaw-wait");
    this.wait.appendChild(this.box("luaw-title", "LUAW"));
    this.text = this.box("luaw-text", es ? "Buscando LUAW..." : "Looking for LUAW...");
    this.wait.appendChild(this.text);
    if (onClose) {
      const x = this.box("luaw-close", "X");
      x.addEventListener("click", onClose);
      this.wait.appendChild(x);
    }
    root.appendChild(this.wait);
    window.addEventListener("message", this.onMessage);
    this.load();
  }

  box(cls, text) {
    const d = document.createElement("div");
    d.className = cls;
    if (text)
      d.textContent = text;
    return d;
  }

  load() {
    this.ready = false;
    this.wait.style.display = "";
    // Marco nuevo en cada intento: el que falló queda en la página de error del navegador y ya no sale de ahí.
    if (this.frame)
      this.frame.remove();
    this.frame = document.createElement("iframe");
    this.frame.className = "luaw-frame";
    // LUAW usa el primer puerto libre desde el 47111: casi siempre ese; uno de cada dos intentos prueba otro.
    this.port = 47111 + (this.tries % 2 ? 1 + (this.tries >> 1) % 9 : 0);
    this.frame.src = `http://127.0.0.1:${this.port}/efb?t=${Date.now()}${this.query ? "&" + this.query : ""}`;
    this.root.insertBefore(this.frame, this.wait);
    if (this.tries < 3)
      console.log(`LUAW: buscando en el puerto ${this.port}`);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => {
      if (this.ready)
        return;
      this.tries++;
      this.text.textContent = this.waitText;
      this.load();
    }, 4000);
  }

  message(e) {
    const m = e.data;
    if (!this.frame || e.source !== this.frame.contentWindow || !m || typeof m !== "object")
      return;
    if (m.luaw === "hello") {
      console.log(`LUAW: conectada en el puerto ${this.port}, ${window.innerWidth}x${window.innerHeight}`);
      this.ready = true;
      this.tries = 0;
      this.wait.style.display = "none";
    } else if (m.luaw === "focus") {
      this.focusField();
    } else if (m.luaw === "blur") {
      this.blurField();
    } else if (m.luaw === "lost") {
      this.load(); // LUAW se cerró: se vuelve a buscar
    } else if (m.luaw === "close" && this.onClose) {
      this.onClose();
    }
  }

  toFrame(m) {
    if (this.frame && this.frame.contentWindow)
      this.frame.contentWindow.postMessage(m, "*");
  }

  // Los campos de texto (como los de la API de la EFB): sin esto las teclas las recibe el avión.
  focusField() {
    if (this.focused || typeof Coherent === "undefined")
      return;
    this.focused = true;
    Coherent.trigger("FOCUS_INPUT_FIELD", { title: "LUAW", description: "", default_text: "", is_numeric: false, is_efb: this.isEfb });
    Coherent.on("SetInputTextFromOS", this.onOsText);
    Coherent.on("mousePressOutsideView", this.onOutside);
  }

  blurField() {
    if (!this.focused)
      return;
    this.focused = false;
    Coherent.trigger("UNFOCUS_INPUT_FIELD", "luaw");
    Coherent.off("SetInputTextFromOS", this.onOsText);
    Coherent.off("mousePressOutsideView", this.onOutside);
    this.toFrame({ luaw: "blurred" });
  }

  // Con la app cerrada ni se busca ni se dibuja (consumo).
  pause() {
    clearTimeout(this.timer);
    this.blurField();
    this.toFrame({ luaw: "pause" });
  }

  resume() {
    this.toFrame({ luaw: "resume" });
    if (!this.ready)
      this.load();
  }

  destroy() {
    clearTimeout(this.timer);
    this.blurField();
    window.removeEventListener("message", this.onMessage);
  }
}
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
