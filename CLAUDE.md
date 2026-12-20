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

## Principios técnicos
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
