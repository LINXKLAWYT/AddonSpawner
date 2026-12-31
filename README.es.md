# Add-on Spawner 1.0

*[English](README.md)*

**[Descargar](../../releases/latest)** · [Todos mis mods de GTA V](https://linxklawyt.github.io/klaw-gta-mods/)

Encuentra los vehículos ADD-ON de GTA V, los enseña por tipo y con foto, y los saca. No hay que escribir sus nombres.

Basado en [Add-On Vehicle Spawner, de ikt](https://github.com/ikt32/GTAVAddonLoader), escrito de nuevo en C# con otros menús y funciones.

## Requisitos

- GTA V **Legacy**, modo historia. No sirve para GTA Online ni GTA V Enhanced.
- [ScriptHookV](https://www.dev-c.com/gtav/scripthookv/)
- [ScriptHookVDotNet 3](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases), 3.7 o posterior
- [NativeUICompat](https://github.com/LINXKLAWYT/NativeUICompat) (incluido)

## Instalación

1. Cierra el juego.
2. Copia la carpeta `scripts` del ZIP en la carpeta de GTA V, donde está `GTA5.exe`.
3. Entra en el modo historia y pulsa **L**.

## Cómo se usa

- Los vehículos salen por tipo, o por marca si lo cambias en *Configuración*. También hay un buscador.
- En *Configuración*: subirse al aparecer, cambiarlo por el actual, rendimiento al máximo y más.
- Para ponerlo en español: *Settings > Language > Español*.

### Fotos

- **Las tuyas:** en `scripts/AddonSpawner/Photos`, con el nombre del modelo: `micoche.jpg`. PNG, JPG y BMP de cualquier tamaño. El menú dice el nombre que necesita cada una. Las imágenes del mod original (`AddonSpawner/img`) también sirven.
- **Desde el juego:** en *Fotos*, una a mano o todas las que faltan automáticamente. El juego tiene que estar en ventana sin bordes.

Los nombres se leen de los dlcpacks. Los cifrados también funcionan, pero enseñan un número en vez del nombre.

## Estado

Funciona en el juego con la versión **1.0.3889.0**.

## Compilar

Con el [SDK de .NET](https://dotnet.microsoft.com/download) y Git:

```
git clone https://github.com/LINXKLAWYT/NativeUICompat
git clone https://github.com/LINXKLAWYT/AddonSpawner
dotnet build -c Release AddonSpawner/src
```

En `tests` están las comprobaciones.

## Hecho con IA

El código está escrito con una IA (Claude). La idea, las decisiones y las pruebas en el juego son de Klaw.

## Créditos y licencia

Basado en el trabajo de [ikt](https://github.com/ikt32). Mozilla Public License 2.0: mira `LICENSE`. Los archivos basados en el original son `src/Catalogue.cs` y `src/AddonSpawner.cs`.
