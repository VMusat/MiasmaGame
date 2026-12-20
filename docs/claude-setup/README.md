# Configuración de Claude Code

- Los subagentes del proyecto viven en `.claude/agents/` (única copia; Claude Code los carga desde ahí).
- La bóveda de diseño está añadida como carpeta adicional en `.claude/settings.json` (`permissions.additionalDirectories`): basta con abrir `claude` en `E:\MiasmaGame`, sin `--add-dir`.
- Los permisos del proyecto también están en `.claude/settings.json`:
  - se permiten sin preguntar las tareas rutinarias (compilar, ejecutar pruebas y capturas, `git status/diff/log`);
  - siempre se pregunta antes de `git push`, borrados e instalaciones.
- Para ajustes personales que no deban ir a git, usa `.claude/settings.local.json` (ignorado por git).
