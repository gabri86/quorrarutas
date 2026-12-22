# Quorra Rutas

Cargás las direcciones que tenés que visitar, en cualquier orden, y te dice en qué orden conviene ir
para manejar lo menos posible. Google Maps te lleva de una parada a la siguiente. Corre en casa, con Docker.

## Preparar Google

Hace falta una cuenta de Google Cloud con una tarjeta cargada. Google regala 10.000 usos por mes de cada
servicio, y la app se frena sola a los 9.000.

1. En [Google Cloud](https://console.cloud.google.com) creá un proyecto, `Rutas`, y activale la facturación.
   Usalo solo para esto: la cuota gratis se comparte entre todos los proyectos de la cuenta de facturación.
2. En *APIs y servicios → Biblioteca* habilitá: **Maps JavaScript API**, **Places API (New)**,
   **Geocoding API** y **Routes API**.
3. En *Credenciales* creá dos claves de API:

   | Clave | Restricción de aplicación | Restricción de API |
   |---|---|---|
   | `Rutas servidor` | Ninguna | Places API (New), Geocoding API y Routes API |
   | `Rutas mapa` | Sitios web: `https://rutas.quorra.win/*` | Maps JavaScript API |

   La del mapa la ve el navegador, por eso solo sirve desde tu dominio. La del servidor no la compartas con nadie.
4. En *Google Maps Platform → Cuotas* bajá los límites, por si se filtra una clave. Donde haya límite por día,
   poné 1.000. Routes solo tiene límite por minuto: poné 700, que alcanza para un recorrido de 25 paradas.
5. En *Facturación → Presupuestos y alertas* creá un presupuesto de 1 dólar con aviso por mail. Avisa, pero no corta.

## Instalar en el OMV

1. En *Storage → Shared Folders* creá `rutas-datos` y `rutas-backups`, y anotá la ruta completa de cada una.
2. En *Services → Compose → Files* agregá un archivo, pegá [docker-compose.omv.yml](docker-compose.omv.yml),
   cambiá las líneas marcadas y levantalo. La imagen tiene que ser pública en GitHub.
3. En Cloudflare Tunnel agregá `rutas.quorra.win` → `http://172.17.0.1:8998`.
4. Entrá a `https://rutas.quorra.win`. En el celular, *Agregar a pantalla principal* la instala.
5. En *Lugares* guardá tu casa: va a ser el punto de salida de cada recorrido.

Para actualizar, cambiá el número de versión de la imagen y volvé a levantarlo. Si no arranca, el motivo está
en los logs del contenedor. Cambiar la contraseña en el archivo cierra las sesiones abiertas.

## Cosas que conviene saber

- **Menos distancia:** compara los caminos que Google recomienda entre cada par de paradas, sin tráfico. Hasta
  16 paradas prueba todas las combinaciones; de 17 a 25 busca un orden muy bueno, pero puede no ser el mejor.
- **La línea del mapa** une las paradas en orden. No dibuja las calles.
- **Reordenar en camino** sale desde tu ubicación. Si no la puede obtener, desde la última parada hecha.
- **Consumo:** ordenar gasta paradas × paradas, unos 256 usos con 15. Si se llega al tope, ordena en línea recta y avisa.
- **Direcciones dudosas:** si Google encuentra solo la calle, la parada queda marcada para corregirla en el mapa.
- **Coordenadas de Google:** sus condiciones permiten guardarlas 30 días. Después se borran y se piden de
  nuevo si hacen falta. Las que corregís a mano quedan para siempre.
- **Backups:** uno por día, los últimos 14, en la carpeta de backups. Para volver a uno, detené el contenedor, copialo
  como `rutas.db` en la carpeta de datos y borrá `rutas.db-wal` y `rutas.db-shm` si están.

## Desarrollo

Hacen falta .NET 10 y Node 24. Arranca en modo de prueba, sin Google; la contraseña está en `appsettings.Development.json`.

```sh
npm --prefix src/web ci
npm --prefix src/web run build
dotnet run --project src/QuorraRutas.Web
dotnet test
```

Para publicar una versión, subí un tag como `v0.1.0`: GitHub arma la imagen.
