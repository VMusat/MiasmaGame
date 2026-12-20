# Prompt inicial para Claude Code

> Histórico: este es el prompt con el que arrancó el proyecto (Hito 0, 2026-12-20). Hoy la bóveda ya está configurada en `.claude/settings.json`, así que basta con abrir Claude Code en `E:\MiasmaGame` (en modo plan al empezar un hito):
>
> ```
> claude --permission-mode plan
> ```

---

Hola. Vamos a empezar MiasmaGame, un videojuego en Godot 4 con C#. Hablaremos en español, pero todo el código, la interfaz y el juego van en inglés.

Antes de proponer nada:

1. Lee el `CLAUDE.md` de este proyecto y los subagentes de `.claude/agents/`.
2. En la bóveda de diseño (`C:\Users\Valentin\Documents\CamapañaDyD\Campaign\Juego\`), lee en este orden: `Juego - Visión`, `Juego - Decisiones`, `Juego - Prototipo 1` y `Juego - La miasma`. Las demás notas `Juego -` y el resto de la bóveda, solo si las necesitas.

Después prepara un **plan para el Hito 0 (preparación)** de `Juego - Prototipo 1`, que incluya:

- Qué hay que instalar (Godot 4 .NET, .NET SDK y lo que falte), con versiones, y cómo comprobar que funciona. Revisa primero qué tengo ya instalado.
- La estructura de la solución. Mi propuesta: el núcleo de la simulación en una biblioteca C# pura sin Godot, un proyecto de pruebas para ella y el proyecto de Godot que la usa. Dime si estás de acuerdo o qué cambiarías.
- El framework de pruebas y cómo se ejecutan sin pantalla, tanto el núcleo como la integración con Godot.
- La inicialización de git y la creación de `docs/setup.md`.
- Un esquema breve de cómo abordarías después el **Hito 1** (personaje y cámara) y el **Hito 2** (simulación de la miasma), sin detallarlos todavía.

Usa los subagentes solo si aportan algo (por ejemplo, el `explorer` para comparar frameworks de pruebas). Termina el plan con las **dudas y decisiones** que necesites de mí. No instales ni programes nada hasta que apruebe el plan.
