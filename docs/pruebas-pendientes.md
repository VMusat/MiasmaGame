# Pruebas pendientes de Valentin

Lo que solo puede juzgar una persona jugando. Está en español porque es para Valentin.
**Desde el 2026-12-22 no puede jugar durante un tiempo**, así que el trabajo sigue y todo se apunta aquí.

- **Cuándo:** fecha y commit en que entró, por su código o por el principio de su título (`git log --oneline`).
- **Simulado:** lo que ya se ha comprobado sin una persona.
- **Dónde se ajusta:** el archivo o nodo con los números.
- Al probar algo, se marca con ✔ y se anota el resultado.

## Hito 8 · La región, el campamento y la expedición
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| **La miasma vista de lejos** (por ahora solo en vídeo) | 2026-12-25 · «Milestone 8 step 0» | ¿Se entiende el paso desde arriba? ¿Se nota el cambio al acercarse? | Sin salto entre fotogramas; mismo coste | `far_body` y `fog_length` en `miasma_veils.gdshader` |
| **El reparto de la región** (por ahora solo el mapa: `scripts/levels.ps1 -Region`) | 2026-12-27 · «Milestone 8 step 1» | ¿Te gusta el reparto y las distancias? Hay riscos entre los pasos para que no se puedan rodear | Unos 53 s del campamento a cualquier puesto sin esperar a la miasma; se llega a todo; ningún rodeo | `game/scenes/regions/twisted_wood.tscn` |

## Hito 7 · Lenguas, vida y el perro de dos cabezas
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| **Los acompañantes se apartan del perro**, cada uno a su manera; curandero y peregrino a veces se quedan paralizados («I can't move!») | 2026-12-24 · «Companions step aside» | ¿Se nota quién es ágil y quién no? ¿La parálisis da pena o rabia? ¿Hace falta poder ayudarlos? | Mordiscos por ataque: cazador 0 %, muchacho 11 %, leñador 22 %, buhonero 40 %, curandero 45 %, peregrino 52 %; sin apartarse, 98 %. En El Río bajan de 1,2 a 0,35 por travesía | `CompanionDodge`; rasgos en `CompanionRoster` |
| **La escolta completa en El Río con el perro** | 2026-12-24 · cierre del hito | ¿Hay tensión de principio a fin? En el vídeo, la primera mitad es esperar al vado sin perro | 13 de 20 llegan | Sitio del perro en `river.tscn` |
| **Tres ataques, la ronda, El Río y la pareja** (uno en El Río; para ver dos: `STALKERS=2` antes de abrir el juego) | 2026-12-24 · «The dog goes round, attacks in three ways and hunts in pairs» | ¿La ronda da miedo o da tregua? ¿Se distingue a tiempo si va a saltar, a pasar corriendo o a entrar por el costado? ¿Son útiles las rocas de El Río? Con dos: ¿se entiende que se turnan, o agobia? | Al que planta cara lo ronda 3,6 s; al que huye lo ataca sin rondar. Plantar cara y apartarse a tiempo: 11 de 20 partidas con un mordisco como mucho. En El Río llegan 13 de 20 con un perro y con dos; trepar salva 20 de 20. Dos: 126 de 126 ataques alternados, nunca a la vez, a 144° uno del otro | `StalkerTuning`: grupos de la ronda (`Circles…`), la carrera (`Rush…`, `StrikesFor`) y la pareja (`Between`, `WaitsForOther`) |
| **El perro persigue, salta y muerde** (claro de pruebas; F12 lo trae a cualquier nivel) | 2026-12-23 · «The dog chases, leaps and bites» | ¿Es tenso o injusto? ¿Da tiempo a esquivar cuando ya está en el aire? ¿El gruñido avisa bien? **Nadie lo ha escuchado.** ¿Aburre esperar en la roca (unos 20 s)? ¿Se entiende que va a por el más aislado? ¿Hace falta que el cuerpo acuse el mordisco? | 20 partidas de 40 s por estilo, contando las de un mordisco como mucho: trepar 20, esconderse 17, quebrar 16, huir recto 4 (casi 3 mordiscos de media). Separado te muerde a ti primero 20 de 20; en grupo, 10. Siempre avisa al menos 0,6 s antes | `StalkerTuning` (núcleo); la huida, en `CompanionTuning`, grupo «Stalkers» |
| **El perro ve, oye y ronda** (claro de pruebas: F10 hasta «Test clearing»; F12 lo trae a cualquier nivel) | 2026-12-23 · «The dog sees, hears» | Con F3: ¿se entiende por qué te ha notado? ¿Da tiempo a esconderse desde que gira la primera cabeza? ¿Es demasiado listo o demasiado torpe? ¿Sin F3 se le nota la sospecha? | A unos 13 m y quieto, está seguro de ti en unos 5 s. No ve a través de roca, tronco ni niebla densa, ni a su espalda. Si te pierde, va a donde te vio, busca 10 s y se va | `StalkerTuning` (núcleo); alcance de los ruidos en `StalkerPack` |
| **Lenguas dañinas** (El Pulmón): salen a por quien se queda unos 3 s a menos de 3 m del borde, fuera de un refugio | 2026-12-23 · «Harmful tongues» | ¿Se distinguen de las decorativas? ¿Da tiempo a apartarse con 1,5 s de aviso? ¿Te las encuentras alguna vez o casi nunca? ¿Se oye el aliento? **Nadie lo ha escuchado** | Una lengua quita del 12 al 41 % de disolución (62 % como mucho) a quien no se mueve. En 20 partidas de El Pulmón **no salió ninguna**: los jugadores simulados esperan en los refugios. A quien se queda junto al borde, 2-3 por minuto | `Tongues` en la raíz de cada nivel; `TongueSettings` |
| **Cuerpo del perro de dos cabezas**, todavía sin inteligencia (solo en vídeo: escena `BeastStage`) | 2026-12-23 · «The two-headed dog: its body» | ¿Da miedo? ¿El tamaño (0,95 m a la cruz) es el que imaginabas? ¿Se nota que cada cabeza va a lo suyo? | Las patas apoyadas no resbalan, no se estiran, y las cabezas apuntan por separado | `BeastShape` (medidas), `BeastMesh` (aspecto), `BeastAnimator` (movimiento) |
| Barra de vida, avisos de herida y final (**F11** quita 25) | 2026-12-23 · «Life, apart from dissolution» | ¿Se ve a tiempo cuánta queda? ¿Se nota de qué lado viene el golpe? ¿Que solo se recupere en refugios es demasiado duro? | Cuatro mordidas acaban la partida; el acompañante cae y se rescata | `PlayerHealth` (`RestRate`), `HealthSettings` |

## Hito 5 · Viento, fuentes y niveles
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| Los seis niveles, por ahora solo en mapa (con ruinas, rocas y miradores) | 2026-12-22 · «Milestone 5 steps 2 and 3» | Mirando los mapas: ¿cuáles apetece jugar? ¿Te convencen las notas de originalidad y espectacularidad? | Los cinco jugadores simulados; ventana mínima en todos los tramos | `levels/*.json`, `scripts/levels.ps1` |
| **El Río, El Pulmón y El Ojo en 3D. F10 pasa al siguiente** | 2026-12-22 · «Milestone 5 steps 4 to 6» | Lo primero: ¿divierte o aburre? ¿Se entiende qué hacer sin explicación? ¿Son demasiado cortos o fáciles? | 36 partidas en el juego completo: llegan todas, con los dos acompañantes y sin caídas, en 10–48 s. **Seguramente son demasiado fáciles** | `game/scenes/levels/*.tscn` (nodos), luego `levels.ps1 -Export` |
| **Los tres niveles, endurecidos: miasma más letal, más densa y el doble de rápida, con calmas falsas** | 2026-12-22 · «Harder levels» | ¿Ahora se pasan de difíciles? ¿Se entiende que hay calmas falsas y que Leer las distingue? ¿2 s en el corazón es demasiado poco? ¿Da tiempo a salvar a un acompañante? | Quien lee llega sin morir en 23 de 24 partidas; quien va a ciegas, en 13 de 36 | `Pace` en la raíz de cada escena; `Share` y `Phase` en las fuentes; `DissolutionMeter` (segundos); `CompanionTuning.LeavesAt` |
| **La miasma por capas: velos, frentes con lóbulos, hilos, lenguas y bruma en bancos** | 2026-12-23 · «Miasma in layers» | ¿Sigue pareciendo humo? ¿Se distingue lo dañino de la bruma? ¿Engaña el borde, que ahora sobresale o se mete algo más de un metro? ¿Va fluido? | Capturas de antes y después; las 60 partidas dan el mismo resultado | `MiasmaLook`, grupo *Veils and tongues*; `HighDensity` y `HighBanks` |
| Escala y rapidez del juego: más espacio y personajes más lentos (idea de Valentin, 2026-12-23) | Sin hacer | Al jugar: ¿falta sitio para maniobrar? ¿Se va demasiado deprisa? | No | `MobilityCharacter` y `CompanionProfile` (velocidades); tamaño de cada nivel |
| Alguien te espera en el farol (Pulmón) | 2026-12-22 · «Milestone 5 steps 4 to 6» | ¿Apetece ir a buscarlo? ¿Se le ve desde la entrada? | Espera, se une al llegar y sale contigo | `LevelRun`, `SomebodyWaits` en la escena |
| Avisos del viento: hojas, ramas y silbido 2 s antes; las grietas se encienden | 2026-12-22 · «Milestone 5 steps 4 to 6» | ¿Se nota el aviso? ¿Bastan 2 s? ¿El silbido cansa? **Nadie lo ha escuchado** | Van 2 s por delante; muchas más hojas en el pico que en la calma | `WindSigns` (`Lead`, `Volume`), `branches.gdshader` |
| Árboles torcidos por el viento, piedras gastadas, faroles y hora del día ✦ | 2026-12-22 · «Milestone 5 steps 4 to 6» | ¿Leen los árboles como pista de por dónde sopla? ¿Gusta el ambiente? | Vídeos y capturas | `LevelDressing`, `LevelMeshes`, grupo *Hour* de cada escena |
| El tronco del Río: los acompañantes miedosos se quedan y hay que acompañarlos (E) | 2026-12-22 · «Milestone 5 steps 4 to 6» | ¿Compensa frente al vado? | Una partida: cruzó uno, el otro no se atrevió y el jugador simulado no volvió a por él | `river.tscn` |

## Hito 4 · Corte y Leer
| ¿Qué? | Cuándo | En qué fijarse | Simulado | Dónde se ajusta |
|---|---|---|---|---|
| Apuntar al centro de un muro o de la bruma | 2026-12-22 · «Milestone 4 step 1» | ¿Cae donde esperas? ¿Se entienden vertical = delante, horizontal = a lo ancho, diagonal = entre medias? | 120 situaciones: más del 90 % de los verticales abren paso | `CutShape` en `StrokeAim.cs` |
| El golpe, la brecha en la bruma y los dos muros altos | 2026-12-22 · «Milestone 4 step 2» | ¿Satisface? ¿8 s son cómodos? ¿Molesta que un corte horizontal te eche encima media miasma? | Un muro de 3,5 m se abre en 0,4 s y dura unos 8 s; se puede rodear | `Concentration` (grupo del Corte), `MiasmaLook` grupo *Tear*, `MiasmaWall.ForPrototype` |
| Trazo, huella en el suelo y coste en la barra | 2026-12-22 · «Milestone 4 step 3» | ¿La huella ayuda o distrae? ¿Se distinguen los dos fallos? | La huella está despejada al 90 % a los 2 s | `StrokeTrail`, `CutFootprint` |
| Leer: concentrarse resalta, motas de dirección, y aguantar enseña el futuro | 2026-12-22 · «Milestone 4 step 4» | ¿Se entiende el naranja sin explicación? ¿1,2 s de espera es natural? ¿Andar despacio concentrado sirve? | Lo mostrado es exactamente lo que pasa después | `Concentration` (*Read…*), `MiasmaLook` grupo *Focus*, `FlowMotes`, `ForesightView` |
| Gestos (mano a la sien, tajo según la inclinación, respingo) y sonidos del Corte | 2026-12-22 · «Milestone 4 step 5» | ¿El tajo acompaña? ¿Los sonidos gustan, cansan, están equilibrados? ¿El susurro avisa a tiempo del cierre? | No saturan ni chasquean; nadie los ha escuchado | `BodyAnimator.Slash`, `AbilitySounds`, `AbilityVoice.Volume` |
| Reconocer línea, círculo, zigzag y punto | 2026-12-22 · «Milestone 4 step 3» | Dibujar cada forma unas 20 veces: se graban solas en `user://strokes.jsonl` para ajustar | Trazos generados: ≥ 90 % de acierto y < 2 % de cortes falsos | `StrokeShapes` |

**Cruces simulados de los dos muros** (`scripts/playsim.ps1 -Scene WallSim`, 30 partidas, 2026-12-22): cruzan siempre los tres y nadie cae; 24 de 30 con un solo corte (unos 16 de aspecto). **A vigilar:** con la orden «a su aire», alguno vuelve paseando hacia el muro recién cruzado; y volver a cortar cerca puede echarte miasma encima (15 % de disolución en el peor caso).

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
| Caídas con peso: rodillas (> 1,5 m), manos (> 2,4 m) o voltereta si llegas con carrera | 2026-12-22 · «Weight» | ¿El segundo que cuesta levantarse es peso o castigo? | Capturas y tiempos | `Weight` (`HeavyFrom`, `HardFrom`) |
| Tropiezo al correr contra un escalón de más de 22 cm (saltarlo o andar lo evita) | 2026-12-22 · «Weight» | ¿Se entiende la causa? ¿Cansa? | 72 s corriendo por el bosque: 0; andando nunca | `Weight.StumbleRise`, `Respite` |
| Resbalón al bajar corriendo una cuesta de más de 30° y paso más lento cuesta arriba | 2026-12-22 · «Weight» | ¿Se nota lo justo? | Regla probada; casi no hay cuestas así en el mapa actual | `Weight.SlipDegrees`, `Uphill` |
| Manos en troncos y rocas al pasar; agarrado a un árbol no pierdes el equilibrio | 2026-12-22 · «Weight» | ¿Se ve natural o como un tic? | La mano queda sobre la corteza | `BodyRig.FindGrips`, `HoldMask` |
| Acompañantes torpes en el tronco: si corres o te alejas más de 8 m, avisan («wait, slowly!»), caen y se agarran | 2026-12-22 · «Companions on edge» | ¿Se entiende que es por apurarlos? ¿Da tiempo a frenar? | Los ágiles nunca caen; los torpes tardan 2,5–5 s apurados y avisan a la mitad; esperando, cruzan siempre | `CompanionUnease`, `CompanionTuning.HurriesFrom` |
| **E** junto a un colgado: subirlo | 2026-12-22 · «Companions on edge» | ¿Llegas a tiempo? (12–28 s según su aguante) | Se sube; si nadie va, resbala y sigue desde abajo | `CompanionHelp`, aguante del perfil |
| **E** desde arriba: izar a quien no puede trepar (hasta 2,6 m) | 2026-12-22 · «Companions on edge» | ¿Se descubre? ¿Se entiende que hay que asomarse al borde? | El peregrino sube a la roca de 1,7 m; izar a alguien al tronco es también llevarlo hasta el otro lado (añadido en «Simulated players») | `CompanionHelp` |
| **E** junto a quien no ve camino: acompañarlo por el tronco | 2026-12-22 · «Companions on edge» | ¿Gusta como momento de grupo o es un trámite? | Cruza si no corres | `CompanionHelp`, `CompanionBrain.BeLed` |
| En el tronco, jugador y acompañantes se atraviesan al cruzarse | 2026-12-22 · visto en las partidas simuladas | ¿Molesta? ¿Mejor que se aparten, o que se agachen para dejarte pasar? | Pasa al volver atrás por alguien | `CompanionBrain.KeepRoom` |

**Partidas simuladas** (`scripts/playsim.ps1`, 60 partidas, 2026-12-22): con cuidado o andando se llega siempre con los dos acompañantes (40 de 40); corriendo se deja a alguien atrás en una de cada tres. Tiempos medios: 24 s corriendo, 29–47 s andando, 83–86 s con cuidado. **Sin ver ni simular:** el final de la voltereta y el resbalón en cuestas del mapa real.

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
