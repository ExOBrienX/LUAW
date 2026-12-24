// Arma el paquete "luaw-efb" para la carpeta Community (ADR-233) y los archivos de la ventana de la barra (ADR-235). Sin dependencias de npm: la API de la EFB viene ya
// compilada en el SDK de MSFS 2024 (MIT, Asobo Studio); aquí se junta con la app en un solo archivo.
// Uso: node tools/SimATC.EfbApp/build.mjs
import { createHash } from "node:crypto";
import { copyFileSync, cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const sdk = process.env.MSFS2024_SDK ?? "C:/MSFS 2024 SDK/";
const api = join(sdk, "Samples/DevmodeProjects/EFB/PackageSources/efb_api/dist/index.js");
if (!existsSync(api)) {
  console.error(`Falta la API de la EFB del SDK: ${api} (o define MSFS2024_SDK).`);
  process.exit(1);
}
const version = /<VersionPrefix>([^<]+)</.exec(readFileSync(join(here, "../../Directory.Build.props"), "utf8"))[1];

// El módulo del SDK importa "@microsoft/msfs-sdk", que en el simulador es la variable global msfssdk.
const NEEDED = ["App", "AppView", "Efb"];
let code = readFileSync(api, "utf8");
const imports = [...code.matchAll(/^import \{([^}]*)\} from "@microsoft\/msfs-sdk";$/gm)];
if (imports.length !== 1 || /^import (?!\{[^}]*\} from "@microsoft\/msfs-sdk")/m.test(code))
  throw new Error("La API de la EFB cambió de forma: revisar los import.");
code = code.replace(imports[0][0], `const {${imports[0][1].replace(/ as /g, ": ")}} = window.msfssdk;`);
const exported = /^export \{([\s\S]*?)\};?\s*$/m.exec(code);
if (!exported || !NEEDED.every((n) => exported[1].split(",").some((e) => e.trim() === n)))
  throw new Error("La API de la EFB cambió de forma: revisar los export.");
code = code.replace(exported[0], "");
const src = (name) => readFileSync(join(here, "src", name), "utf8");
if (!/\bFSComponent\b/.test(imports[0][1]))
  throw new Error("La API de la EFB ya no importa FSComponent.");
const bundle = `/* LUAW para la EFB. Incluye la API de la EFB de MSFS 2024: Copyright Asobo Studio, licencia MIT. */
(function () {
"use strict";
${code}
${src("host.js")}
${src("app.js")}
})();
`;

const out = join(here, "dist/luaw-efb");
rmSync(out, { recursive: true, force: true });
const app = join(out, "html_ui/efb_ui/efb_apps/LuawApp");
mkdirSync(app, { recursive: true });
writeFileSync(join(app, "LuawApp.js"), bundle);
writeFileSync(join(app, "LuawApp.css"), src("host.css") + ".luaw-efb { position: absolute; top: 0; right: 0; bottom: 0; left: 0; }\n");
writeFileSync(join(app, "icon.svg"), src("icon.svg"));

// La ventana de la barra.
const bar = join(here, "dist/luaw-toolbar/html_ui");
rmSync(join(here, "dist/luaw-toolbar"), { recursive: true, force: true });
const panel = join(bar, "InGamePanels/LuawPanel");
mkdirSync(panel, { recursive: true });
mkdirSync(join(bar, "icons/toolbar"), { recursive: true });
const from = (name) => readFileSync(join(here, "panel", name), "utf8");
// Los estilos van dentro de la página: el simulador guarda los .css en memoria y seguía usando los viejos tras compilar.
writeFileSync(join(panel, "LuawPanel.html"), from("LuawPanel.html").replace("/*LUAW*/", () => src("host.css") + from("panel.css")));
writeFileSync(join(panel, "LuawPanel.js"), src("host.js") + from("panel.js"));
writeFileSync(join(bar, "icons/toolbar/ICON_TOOLBAR_LUAW.svg"), from("ICON_TOOLBAR_LUAW.svg"));

// La miniatura que pide el Project Editor (LuawEfbProject.xml: cargar la app con el juego abierto); es la del ejemplo del SDK.
for (const name of ["luaw-efb", "luaw-toolbar"]) { // una carpeta por paquete: el editor da error si la comparten
  const info = join(here, "PackageDefinitions", name, "ContentInfo");
  mkdirSync(info, { recursive: true });
  copyFileSync(join(sdk, "Samples/DevmodeProjects/EFB/PackageDefinitions/mycompany-efb-templateapp/ContentInfo/thumbnail.jpg"), join(info, "thumbnail.jpg"));
}

// El .spb que registra el botón lo compila el Project Editor y se guarda en panel/. Si cambia su XML hay que recompilarlo (Build All),
// copiarlo de Packages/luaw-toolbar/InGamePanels y actualizar esta huella.
const spbXml = readFileSync(join(here, "PackageSources/InGamePanels/luaw-toolbar.xml"), "utf8").replaceAll("\r\n", "\n");
if (createHash("sha256").update(spbXml).digest("hex") !== "60b6638418e425de76da1929188a8a92531eaad8daf50733b361208403c58627")
  throw new Error("luaw-toolbar.xml cambió: recompila el .spb y actualiza la huella en build.mjs.");
const toolbar = join(here, "dist/luaw-toolbar");
mkdirSync(join(toolbar, "InGamePanels"), { recursive: true });
copyFileSync(join(here, "panel/luaw-toolbar.spb"), join(toolbar, "InGamePanels/luaw-toolbar.spb"));

// Los dos paquetes quedan listos en data/msfs: LUAW los lleva consigo y los instala desde Configuración (ADR-236), que es quien
// escribe el layout.json con los tamaños y fechas reales de los archivos copiados.
const ship = join(here, "../../data/msfs");
for (const [folder, title, hint, game, compat] of [
  ["luaw-efb", "LUAW EFB", "MISC", "1.9.24", "9.21.0.251"],
  ["luaw-toolbar", "LUAW Toolbar", "UI_PATCH", "1.9.37", "9.35.0.265"], // los que puso el Project Editor al compilar el .spb
]) {
  const root = join(here, "dist", folder);
  const size = readdirSync(root, { recursive: true, withFileTypes: true }).filter((e) => e.isFile()).reduce((a, e) => a + statSync(join(e.parentPath, e.name)).size, 0);
  writeFileSync(join(root, "manifest.json"), JSON.stringify({
    dependencies: [], content_type: "MISC", title, manufacturer: "", creator: "LUAW", package_version: version,
    minimum_game_version: game, minimum_compatibility_version: compat, export_type: "Community", builder: "Microsoft Flight Simulator 2024", package_order_hint: hint,
    release_notes: { neutral: { LastUpdate: "", OlderHistory: "" } }, total_package_size: String(size),
  }, null, 2));
  rmSync(join(ship, folder), { recursive: true, force: true });
  cpSync(root, join(ship, folder), { recursive: true });
}
console.log(`Listo: ${ship} (versión ${version}).`);
