# CLAUDE.md — MiasmaGame

Videojuego de Valentin basado en el setting de su campaña de D&D, los Reinos de la Miasma. RPG de supervivencia en tercera persona, low poly, en el que una niebla viva y letal, la miasma, se simula de verdad y es la base de la jugabilidad.

## Idiomas
- **Conversación con Valentin y documentación de diseño: español.**
- **Código, comentarios, nombres, interfaz del juego, textos del juego, mensajes de commit y documentación técnica del repositorio: inglés.**

## Documentación de diseño (la bóveda)
El diseño vive en la bóveda de Obsidian de Valentin:
`C:\Users\Valentin\Documents\CamapañaDyD\Campaign`

- **Lo que importa está en `Juego/`** (notas `Juego - <Tema>.md`). Orden de lectura:
  1. `Juego - Visión`: qué es el juego y sus pilares.
  2. `Juego - Decisiones`: lo que ya está decidido. No se vuelve a discutir sin motivo.
  3. `Juego - Prototipo 1`: el plan actual, por hitos.
  4. `Juego - La miasma`: comportamiento y simulación de la niebla.
  5. El resto de notas `Juego -` (El Montaraz, Criaturas, Bosque Retorcido, Claros y campamentos, Dirección de arte, Narrativa), solo cuando la tarea las necesite.
- **El resto de la bóveda es el lore de la campaña.** Es referencia y no se lee salvo que haga falta. En el juego **manda la jugabilidad**: el lore inspira, no obliga.
- **En la bóveda solo se escribe dentro de `Juego/`**, y solo cuando Valentin lo pida (por ejemplo, para registrar una decisión en `Juego - Decisiones`). Las convenciones de la bóveda están en su propio `CLAUDE.md`.
- Marcas de las notas: ✦ propuesta pendiente; 📖 inspirado en el canon; `> [!question] Por decidir` para lo abierto.

## Stack
- **Godot 4, versión .NET (C#).** Windows. Teclado y ratón.
- Claude Code instala lo que haga falta (Godot .NET, .NET SDK, herramientas de pruebas). Las versiones instaladas y los pasos se apuntan en `docs/setup.md`.

## Forma de trabajar
- **Un hito por vez**, siguiendo `Juego - Prototipo 1`. Cada hito empieza con un **plan** que Valentin aprueba antes de programar.
- Pasos pequeños, cada uno con algo que se pueda probar o ver.
- Al terminar un hito: explicar en español qué se ha hecho, cómo probarlo y qué decisiones de diseño han surgido.
- **Cierre de hito con parte visual:** capturas con `scripts/capture.ps1` y revisarlas antes de darlo por terminado.
- **Cierre de cada hito:** proponer a Valentin las líneas para `Juego - Decisiones` (fecha · qué · por qué). **No se escriben en la bóveda sin su visto bueno.**
- Valentin conoce algo de C#, pero no es programador de videojuegos: explica las decisiones técnicas con claridad y sin jerga innecesaria.
- Ante una duda de diseño, se pregunta; no se inventa una mecánica sin consultarla.

## Cómo trabajar sin dar palos de ciego
El proyecto es ambicioso: la prueba y error sale cara. Antes de actuar se entiende; antes de pedir, se comprueba.

### Autonomía: qué haces tú y qué pide a Valentin
- **Hazlo tú** siempre que tengas acceso. La bóveda se lee y se escribe directamente (está en las carpetas adicionales; en `Juego/` con su visto bueno). Godot se ejecuta, se importa y se prueba desde la terminal con `$env:GODOT`. Los avisos y errores se leen en la salida de la consola y en los logs de Godot. Lo visual se revisa con `scripts/capture.ps1`.
- **Pide a Valentin solo lo que de verdad requiere a una persona:** la sensación al jugar, decisiones de diseño, cuentas, compras, contraseñas y cambios en su sistema fuera del proyecto.
- Antes de pedirle algo, comprueba que no puedes hacerlo tú. Si se lo pides, explica por qué no puedes.

### Investigar antes de actuar
- **Antes de usar una herramienta, versión o API por primera vez,** consulta su ficha en `docs/tech/`. Si no existe, investiga (documentación oficial de esa versión exacta, notas de la versión, problemas conocidos) y **escribe la ficha antes de usarla**.
- **Ficha de herramienta** (`docs/tech/<herramienta>.md`, en inglés): versión, para qué la usamos, comandos y flujos verificados, rutas de logs y configuración, limitaciones y problemas conocidos, y fuentes con enlace. Se actualiza cada vez que se aprende algo nuevo.
- **Toda investigación termina en un archivo**, nunca solo en la conversación: lo que no está escrito se pierde al cerrar la sesión.

### Ante un error
1. Lee el error **completo** y los logs; no te quedes solo con la primera línea.
2. Formula una hipótesis de la causa y compruébala con la documentación antes de cambiar nada.
3. Cambia **una sola cosa** por intento.
4. **Tras dos intentos fallidos con el mismo enfoque, para:** vuelve a investigar, replantea y, si hace falta, explícale a Valentin qué pasa y qué opciones hay.
5. Cuando se resuelva, apunta la causa y la solución en la ficha de la herramienta (sección *Known pitfalls*).

### Planes
- Cada plan incluye: **supuestos** (y cuáles están verificados), **riesgos**, cómo se comprobará cada paso y qué entradas del registro de incertidumbres toca.
- Para planes, investigaciones y problemas difíciles, usa el modelo más capaz y un esfuerzo alto. Los modelos ligeros, para tareas rutinarias y bien definidas.

### Registro de incertidumbres (`docs/risks.md`)
- Todo lo que no sabemos y podría hundir un hito o el proyecto se apunta allí, con su impacto, cómo se resolverá (normalmente un experimento en `experiments/`) y **antes de qué hito** tiene que estar resuelto.
- **Ningún hito empieza con incertidumbres altas pendientes que lo afecten.** Se resuelven primero.
- Al cerrar un hito se revisa el registro: qué se resolvió, qué apareció nuevo.

## Principios técnicos
- **Antes de tocar `game/`, lee `docs/tech/godot-4.8.md`**: cómo escribir escenas a mano sin errores, cómo comprobarlas sin el editor (`scripts/check-scenes.ps1`) y reglas de C# y rendimiento en Godot 4.8.
- **La simulación de la miasma va separada de lo visual.** El núcleo (rejilla con densidad, velocidad, determinación, porosidad y temperatura) es C# puro, sin dependencias de Godot, para poder probarlo con `dotnet test` sin abrir el motor. Godot solo lee su estado para dibujarlo e introduce fuerzas.
- **Determinismo:** paso de tiempo fijo y nada de aleatoriedad sin semilla. Con el mismo estado y las mismas entradas, el mismo resultado. Hay pruebas que lo comprueban.
- **Conservación:** mover miasma no la crea ni la destruye. Solo crece o desaparece por reglas explícitas. Hay pruebas que lo comprueban.
- **Rendimiento medible:** la simulación tiene un presupuesto de tiempo por paso, y las pruebas avisan si se pasa.
- **Vista de depuración** de la rejilla (densidad, flujo, determinación), que se activa con una tecla.
- **Arte provisional** (cajas, cápsulas, terreno gris) hasta que la mecánica funcione.

## Pruebas
- Núcleo de simulación: pruebas unitarias con `dotnet test` (xUnit v3).
- Integración con Godot: ejecución sin pantalla (`--headless`) con GdUnit4Net, en `game/tests/`.
- Todo de una vez: `.\scripts\test.ps1`. Detalles y avisos en `docs/setup.md`.
- No se da un paso por terminado si las pruebas no pasan.

## Subagentes (`.claude/agents/`)
La sesión principal orquesta y hace la mayor parte del trabajo. **Los subagentes solo se usan cuando aportan algo claro:** una investigación que llenaría el contexto, una tarea especializada y bien delimitada, o una verificación independiente.

| Agente | Cuándo usarlo |
|---|---|
| `explorer` | Comparar opciones antes de decidir (técnicas, librerías, complementos de Godot). Solo lee y prueba en `experiments/` |
| `fog-sim` | Trabajo acotado en el núcleo de la simulación de la miasma |
| `gameplay` | Trabajo acotado en personaje, cámara, controles o NPC |
| `tester` | Escribir y ejecutar pruebas, y verificar un hito de forma independiente |

- Dos agentes nunca editan los mismos archivos a la vez.
- Los equipos de agentes (experimentales) solo se usan si Valentin lo pide, y para explorar, no para programar en paralelo.

## Git
- Commits pequeños, con mensajes en inglés.
- No se sube a ningún repositorio remoto sin preguntar.
