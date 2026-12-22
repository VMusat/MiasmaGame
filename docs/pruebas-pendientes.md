# Pruebas pendientes de Valentin

Lo que solo puede juzgar una persona jugando. Está en español porque es para Valentin.
**Desde el 2026-12-22 no puede jugar durante un tiempo**, así que el trabajo sigue y todo se apunta aquí.

- **Cuándo:** fecha y commit en que entró, por su código o por el principio de su título (`git log --oneline`).
- **Simulado:** lo que ya se ha comprobado sin una persona.
- **Dónde se ajusta:** el archivo o nodo con los números.
- Al probar algo, se marca con ✔ y se anota el resultado.

## Hito 6, bloque B · Cuerpos y movimiento con peso
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| Cuerpos articulados | 2026-12-22 · `5c822b2` | ¿El ritmo de los pasos cuadra con la velocidad? ¿Alguna postura rara? | Los pies no patinan; capturas de cada acción | `BodyAnimator`, `Stride` |
| Siluetas por oficio (F9 cambia de gente) | 2026-12-22 · `5c822b2` | ¿Se distingue a cada uno de lejos? | Capturas | `CompanionLook.Dress` |
| Mano que sigue el trazo (F) | 2026-12-22 · `5c822b2` | ¿Acompaña al dibujo o distrae? | La mano sube y baja | `Concentration`, `BodyAnimator.Gesture` |
| Estamina: correr, trepar y colgarse | 2026-12-22 · «Stamina and high ledges» | ¿Dura bastante la carrera (unos 14 s)? ¿Se recupera a buen ritmo? ¿Molesta quedarse sin aliento huyendo? | Se agota, impide correr y vuelve | `Player.tscn`, grupo *Stamina*; `Stamina` |
| Bordes de 1,9 a 2,6 m: saltar, colgarse y subir (W sube, S suelta) | 2026-12-22 · «Stamina and high ledges» | ¿2,3 s de subida es tensión o espera? ¿Se entiende por qué no subes sin aliento? | 2,2 m se sube; sin estamina se cuelga y resbala; 3 m no se alcanza | `Player.tscn`, grupo *Hanging* |
| Equilibrio en troncos: **Ctrl** = con cuidado; o A/D contra la inclinación | 2026-12-22 · «Balance and edges» | ¿Da tensión sin desesperar? ¿Se ve a tiempo hacia dónde caes? ¿Corriendo es una apuesta que apetece? | Jugadores simulados: con Ctrl 100 %; andando y corrigiendo 100 %; andando sin hacer nada 4 %; corriendo 33–56 % | `Balance` (`Topple`, `Steps`, `Counter`) |
| Paradas en bordes (caída > 1,2 m): soltar y pulsar W = tirarse, S = volver, Ctrl + W = descolgarse, Espacio = saltar | 2026-12-22 · «Balance and edges» | ¿Molesta la parada? ¿Se descubre sola la doble pulsación? | Cada salida probada | `Player.tscn`, grupo *Balance*; `Footing` |
| Llegar corriendo a un borde: patinazo, y si no reaccionas caes y te agarras | 2026-12-22 · «Balance and edges» | ¿Sientes que ha sido culpa tuya? ¿Hay tiempo? (0,8 s) | Se salva con Ctrl o S; se cae y se agarra si no | `Footing.EdgeFall`, `SkidDeceleration` |

## Hito 6, bloque A · Acompañantes con carácter
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| Te siguen por el tronco y *Go there* encima (tecla 3) | 2026-12-22 · `0bbd2e9` | ¿Responden como esperas? ¿Se elige bien el tronco al apuntar? | Cruzan detrás del jugador; quien no puede espera y avisa | `CompanionTuning` |
| Oficios, rasgos y gente al azar (F9) | 2026-12-22 · `0ebca58` | ¿Se nota quién es quién al andar? ¿Alguno desespera? | Escoltas largas sin rezagados | `CompanionRoster`, perfiles en `Forest.tscn` |
| Avisos de miasma | 2026-12-22 · `0ebca58` | ¿Llegan a tiempo? ¿Cansan? | Avisan los atentos y no los demás | `CompanionLookout` |
| Perder y rescatar a un acompañante (E) | 2026-12-22 · `cceb1db` | ¿Se siente como un error tuyo y no como mala suerte? | Tiempos comprobados | `CompanionTuning` |

## Hitos anteriores
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| Miasma dañina y ambiental distintas | 2026-12-22 · `21b792d` | ¿Se distinguen de un vistazo? | Capturas | `MiasmaLook` |
| Disolución, avisos en pantalla y final | 2026-12-21 · `e90993c` | ¿Da tiempo a reaccionar? ¿Es justo el final? | Tiempos comprobados | `DissolutionMeter` |
| Leer el camino dentro de la niebla | 2026-12-21 · `eea2f65` | ¿Te orientas? ¿Se ve al personaje? | Capturas | `FogSilhouette` |
| Viento y ciclos de la miasma | 2026-12-21 · `1a0efcc` | ¿Se percibe el viento? ¿El ritmo es bueno? | Ventanas de paso medidas | `MiasmaTuning` |
| Corte con trazo (F) | 2026-12-21 · `1a0efcc` | ¿Sale a la primera? ¿El coste es justo? | Reconoce líneas rectas | `Concentration` |
