# Jellyfin.Plugin.PerDevicePinLock

Parental PIN lock for Jellyfin. A correct PIN unlocks **one device**. Other devices signed in with the same account stay locked.

Repository: [https://github.com/M3ph1570/control_parental](https://github.com/M3ph1570/control_parental)

Maintainer: [M3ph1570](https://github.com/M3ph1570)

---

## English

### What the plugin does

Per-Device PIN Lock protects selected libraries and Live TV channels behind a PIN. Protection is evaluated per Jellyfin user and per `DeviceId`. Unlocking a phone does not unlock a TV, a browser, or any other client on the same account.

The plugin is native to Jellyfin. It does not use an external service, a reverse-proxy rule, or edits to files under the Jellyfin web directory.

This tree targets **Jellyfin 12.4** (`Jellyfin.Controller` / `Jellyfin.Model` `12.4.0`, `net10.0`, `targetAbi` `12.4.0.0`). To build for another Jellyfin release, change those package versions and set `targetAbi` in `build.yaml` and `manifest.json` to the four-part server version (`10.11.0` → `10.11.0.0`, `12.4.0` → `12.4.0.0`). Jellyfin loads a plugin when its `targetAbi` is less than or equal to the server version.

### How protection is decided

A user is subject to the PIN only when both of these are true:

- the administrator enabled PIN protection for that user
- a PIN hash is stored for that user

A library is protected when its item id is in the administrator's checked list, or when its name contains one of the library name patterns (case-insensitive). Default library patterns are `XXX`, `18+`, `Adult`, `NSFW`, `Adultos`, and `Hentai`. New libraries whose names match a pattern are protected automatically.

An item is protected when it is a Live TV channel matching a Live TV pattern, or when the item or one of its parents is a protected library, or when the item name matches a library name pattern. Default Live TV patterns are `XXX`, `18+`, `Adult`, `NSFW`, and `Adultos`. Live TV matching uses the channel name, tags, and group.

The PIN is stored as SHA-256 of `salt:pin` with a random 16-byte salt. The plain PIN is not saved.

Unlock state lives in memory and is keyed by `UserId` + `DeviceId`. Restarting Jellyfin locks every device again.

### Jellyfin Web

The plugin injects `GET /PerDevicePinLock/client.js` into `/web/` HTML responses. Server web files are not modified. When the plugin rewrites HTML or `/Items` JSON, it asks Jellyfin for an uncompressed body and strips `Content-Encoding`, so Live TV channel clicks keep working in browsers that request gzip.

When a signed-in user who requires a PIN opens a protected library or a matching Live TV view, the script shows a PIN dialog. The script authenticates `Status`, `Unlock`, and `Lock` with the Jellyfin Web session (`Authorization: MediaBrowser` and the current `DeviceId`). It recognizes protected libraries from the route `parentId`, including dashed GUIDs, and from `Id`/`Name` or `id`/`name` in the status payload. A `403` response with `pin_required` also opens the dialog. `POST /PerDevicePinLock/Unlock` unlocks only the current browser `DeviceId`. After a successful unlock the current library view is reopened on this device, without a full page reload. Status, Unlock, Lock, and catalog filtering use the same decoded `DeviceId`, including the value from the authenticated Jellyfin session when the header omits it.

The current device is locked again when:

- the user returns to Home, the root hash, or the login view
- the user signs out (`POST /Sessions/Logout`)
- the administrator locks that device from the plugin page

### Native apps

Android TV, phone apps, and similar clients do not run the web script. The server still hides protected catalog entries and returns HTTP `403` on playback while that device is locked.

To unlock one of those devices, sign in to Jellyfin in a browser and open:

`/PerDevicePinLock/unlock-page`

The page lists the account's active devices. Choose the TV or phone, enter the PIN, and only that `DeviceId` is unlocked. `?deviceId=...` preselects a device.

### Server enforcement

While a device is locked, the middleware:

- removes protected libraries, items, and Live TV channels from `/Items` and `/LiveTv/Channels` JSON responses
- blocks playback paths that contain `/stream`, `/PlaybackInfo`, `/master.m3u8`, `/live.m3u8`, or `/LiveTv/Channels/` (except images) with `403` and `pin_required`

Users who do not require a PIN are unaffected.

### Administration

Dashboard → Plugins → Per-Device PIN Lock opens the settings page. The page lists every Jellyfin user first, then every library:

- Enable protection per user and set or replace a PIN. Leaving the PIN field blank keeps the current hash. A user without a stored PIN is not locked.
- Check the libraries that require a PIN. The list comes from `ILibraryManager.GetVirtualFolders()`.
- Edit library name patterns and Live TV patterns.
- See unlocked `(user, device)` pairs and lock any of them immediately.

### API

| Method | Path | Access | Purpose |
| --- | --- | --- | --- |
| GET | `/PerDevicePinLock/client.js` | Public | Jellyfin Web script |
| GET | `/PerDevicePinLock/unlock-page` | Public page | Unlock UI for native apps |
| GET | `/PerDevicePinLock/Status` | Signed-in user | Current device lock state and protection rules |
| GET | `/PerDevicePinLock/Devices` | Signed-in user | Active sessions for the current account |
| POST | `/PerDevicePinLock/Unlock` | Signed-in user | Validate the PIN and unlock one `DeviceId` |
| POST | `/PerDevicePinLock/Lock` | Signed-in user | Lock one `DeviceId` |
| GET | `/PerDevicePinLock/Admin/Overview` | Administrator | Libraries, patterns, users, unlocked devices |
| POST | `/PerDevicePinLock/Admin/Save` | Administrator | Save libraries, patterns, users, and PINs |
| POST | `/PerDevicePinLock/Admin/Lock` | Administrator | Lock one user device immediately |

### Build

```bash
dotnet publish Jellyfin.Plugin.PerDevicePinLock.csproj -c Release -o ./publish
```

Copy `Jellyfin.Plugin.PerDevicePinLock.dll` into a folder under the Jellyfin plugins directory, for example `plugins/PerDevicePinLock_1.0.0.0/`, add `meta.json` with GUID `8f3c1d2a-6b47-4e91-9c0a-2d7e5f18b4c3` and `targetAbi` `12.4.0.0`, then restart Jellyfin.

### Plugin repository

In Jellyfin Dashboard → Plugins → Repositories, add:

`https://raw.githubusercontent.com/M3ph1570/control_parental/main/manifest.json`

The catalog image comes from `imageUrl` in `manifest.json`, which points to `images/logo.png` on `main`. Tagged releases are built by `.github/workflows/release.yml`. The workflow publishes the DLL, zips it, writes the MD5 checksum, and updates `manifest.json`.

### License

MIT. See `LICENSE`.

---

## Español

### Qué hace el plugin

Per-Device PIN Lock protege bibliotecas y canales de Live TV seleccionados con un PIN. La protección se evalúa por usuario de Jellyfin y por `DeviceId`. Desbloquear un teléfono no desbloquea un televisor, un navegador ni ningún otro cliente de la misma cuenta.

El plugin es nativo de Jellyfin. No usa un servicio externo, una regla de proxy inverso ni modifica archivos del directorio web de Jellyfin.

Este árbol apunta a **Jellyfin 12.4** (`Jellyfin.Controller` / `Jellyfin.Model` `12.4.0`, `net10.0`, `targetAbi` `12.4.0.0`). Para compilar otra versión de Jellyfin, cambie esas versiones de paquete y ponga `targetAbi` en `build.yaml` y `manifest.json` con la versión del servidor en cuatro partes (`10.11.0` → `10.11.0.0`, `12.4.0` → `12.4.0.0`). Jellyfin carga un plugin cuando su `targetAbi` es menor o igual que la versión del servidor.

### Cómo se decide la protección

Un usuario queda sujeto al PIN solo cuando se cumplen las dos condiciones:

- el administrador activó la protección PIN para ese usuario
- hay un hash de PIN guardado para ese usuario

Una biblioteca está protegida cuando su id está en la lista marcada por el administrador, o cuando su nombre contiene uno de los patrones de biblioteca (sin distinguir mayúsculas). Los patrones de biblioteca por defecto son `XXX`, `18+`, `Adult`, `NSFW`, `Adultos` y `Hentai`. Las bibliotecas nuevas cuyo nombre coincida con un patrón quedan protegidas automáticamente.

Un ítem está protegido cuando es un canal de Live TV que coincide con un patrón de Live TV, o cuando el ítem o uno de sus padres es una biblioteca protegida, o cuando el nombre del ítem coincide con un patrón de biblioteca. Los patrones de Live TV por defecto son `XXX`, `18+`, `Adult`, `NSFW` y `Adultos`. La coincidencia de Live TV usa el nombre del canal, las etiquetas y el grupo.

El PIN se guarda como SHA-256 de `salt:pin` con una sal aleatoria de 16 bytes. El PIN en claro no se almacena.

El estado de desbloqueo vive en memoria y se indexa por `UserId` + `DeviceId`. Al reiniciar Jellyfin todos los dispositivos vuelven a quedar bloqueados.

### Jellyfin Web

El plugin inyecta `GET /PerDevicePinLock/client.js` en las respuestas HTML de `/web/`. No se modifican los archivos web del servidor. Cuando reescribe HTML o JSON de `/Items`, pide a Jellyfin el cuerpo sin comprimir y quita `Content-Encoding`, para que el clic en un canal de Live TV siga funcionando en navegadores que piden gzip.

Cuando un usuario autenticado que requiere PIN abre una biblioteca protegida o una vista de Live TV coincidente, el script muestra un diálogo de PIN. El script autentica `Status`, `Unlock` y `Lock` con la sesión de Jellyfin Web (`Authorization: MediaBrowser` y el `DeviceId` actual). Reconoce las bibliotecas protegidas por el `parentId` de la ruta, incluidos los GUID con guiones, y por `Id`/`Name` o `id`/`name` en la respuesta de estado. Una respuesta `403` con `pin_required` también abre el diálogo. `POST /PerDevicePinLock/Unlock` desbloquea solo el `DeviceId` del navegador actual. Tras un desbloqueo correcto se vuelve a abrir la vista actual de la biblioteca en este dispositivo, sin recargar la página entera. Status, Unlock, Lock y el filtro del catálogo usan el mismo `DeviceId` decodificado, incluido el de la sesión autenticada de Jellyfin cuando el encabezado no lo trae.

El dispositivo actual se vuelve a bloquear cuando:

- el usuario vuelve a Inicio, al hash raíz o a la vista de inicio de sesión
- el usuario cierra sesión (`POST /Sessions/Logout`)
- el administrador bloquea ese dispositivo desde la página del plugin

### Aplicaciones nativas

Android TV, las apps de teléfono y clientes similares no ejecutan el script web. El servidor sigue ocultando las entradas protegidas del catálogo y responde HTTP `403` en la reproducción mientras ese dispositivo está bloqueado.

Para desbloquear uno de esos dispositivos, inicie sesión en Jellyfin desde un navegador y abra:

`/PerDevicePinLock/unlock-page`

La página lista los dispositivos activos de la cuenta. Elija el televisor o el teléfono, escriba el PIN y solo ese `DeviceId` queda desbloqueado. `?deviceId=...` preselecciona un dispositivo.

### Control en el servidor

Mientras un dispositivo está bloqueado, el middleware:

- quita bibliotecas, ítems y canales de Live TV protegidos de las respuestas JSON de `/Items` y `/LiveTv/Channels`
- bloquea las rutas de reproducción que contienen `/stream`, `/PlaybackInfo`, `/master.m3u8`, `/live.m3u8` o `/LiveTv/Channels/` (excepto imágenes) con `403` y `pin_required`

Los usuarios que no requieren PIN no se ven afectados.

### Administración

Dashboard → Plugins → Per-Device PIN Lock abre la página de ajustes. La página lista primero todos los usuarios de Jellyfin y después todas las bibliotecas:

- Active la protección por usuario y asigne o cambie un PIN. Si el campo del PIN queda vacío, se conserva el hash actual. Un usuario sin PIN guardado no queda bloqueado.
- Marque las bibliotecas que requieren PIN. La lista sale de `ILibraryManager.GetVirtualFolders()`.
- Edite los patrones de nombre de biblioteca y los patrones de Live TV.
- Vea los pares `(usuario, dispositivo)` desbloqueados y bloquee cualquiera de inmediato.

### API

| Método | Ruta | Acceso | Función |
| --- | --- | --- | --- |
| GET | `/PerDevicePinLock/client.js` | Público | Script de Jellyfin Web |
| GET | `/PerDevicePinLock/unlock-page` | Página pública | Interfaz de desbloqueo para apps nativas |
| GET | `/PerDevicePinLock/Status` | Usuario autenticado | Estado de bloqueo del dispositivo y reglas |
| GET | `/PerDevicePinLock/Devices` | Usuario autenticado | Sesiones activas de la cuenta |
| POST | `/PerDevicePinLock/Unlock` | Usuario autenticado | Valida el PIN y desbloquea un `DeviceId` |
| POST | `/PerDevicePinLock/Lock` | Usuario autenticado | Bloquea un `DeviceId` |
| GET | `/PerDevicePinLock/Admin/Overview` | Administrador | Bibliotecas, patrones, usuarios y dispositivos desbloqueados |
| POST | `/PerDevicePinLock/Admin/Save` | Administrador | Guarda bibliotecas, patrones, usuarios y PIN |
| POST | `/PerDevicePinLock/Admin/Lock` | Administrador | Bloquea de inmediato un dispositivo de un usuario |

### Compilación

```bash
dotnet publish Jellyfin.Plugin.PerDevicePinLock.csproj -c Release -o ./publish
```

Copie `Jellyfin.Plugin.PerDevicePinLock.dll` a una carpeta del directorio de plugins de Jellyfin, por ejemplo `plugins/PerDevicePinLock_1.0.0.0/`, añada `meta.json` con el GUID `8f3c1d2a-6b47-4e91-9c0a-2d7e5f18b4c3` y `targetAbi` `12.4.0.0`, y reinicie Jellyfin.

### Repositorio de plugins

En Jellyfin Dashboard → Plugins → Repositories, agregue:

`https://raw.githubusercontent.com/M3ph1570/control_parental/main/manifest.json`

La imagen del catálogo sale de `imageUrl` en `manifest.json`, que apunta a `images/logo.png` en `main`. Las publicaciones etiquetadas las construye `.github/workflows/release.yml`. El flujo publica la DLL, genera el zip, calcula el MD5 y actualiza `manifest.json`.

### Licencia

MIT. Vea `LICENSE`.
