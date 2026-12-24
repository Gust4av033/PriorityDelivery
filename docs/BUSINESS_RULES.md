# Reglas comerciales y operativas

## Tarifas iniciales (USD)
| Modalidad | Base | Km adicional | Servicio |
|---|---:|---:|---|
| Estándar | 3.50 | 0.35 | Recolección 1–3 h; entrega 3–6 h desde confirmación; admite ruta compartida |
| Express | 5.00 | 0.45 | Recolección 30–60 min; entrega 1–2 h desde confirmación; desvíos compatibles |
| Urgente directo | 7.50 | 0.55 | Exclusivo; ETA de navegación + margen |
| Emergencia 24/7 | 10.00 | 0.65 | Exclusivo; disponibilidad extraordinaria confirmada explícitamente |

- Primeros 3 km incluidos. Recolección: 0.35/km después de 2 km.
- Espera: 10 min gratuitos; después 0.15/min. Mediano +1; grande +2.50.
- Retorno interdepartamental: `0.25 × min(kmRetorno, max(0, kmEntrega − 20))`.
  Esta interpretación conservadora del límite debe validarse comercialmente antes del lanzamiento.
- Festivo +3. No se infiere un calendario: el operador declara el festivo.
- Recargo nocturno inicial **0** porque el encargo no fija importe. Es configurable y nunca se suma a Emergencia.
- Impuesto inicial **0**, sin afirmar exención ni cumplimiento tributario. Configurar solo tras validación profesional.
- `decimal` en backend; redondeo de cada concepto a centavos, alejándose de cero; impuesto sobre subtotal redondeado.
- Una nueva tarifa crea una versión inmutable en borrador, con autor y motivo. No se activa silenciosamente:
  se usa para nuevas cotizaciones solo después de una publicación explícita con vigencia UTC, motivo y
  referencias opcionales de revisión/aprobación. La tarifa activa es la publicación más reciente cuya vigencia
  ya comenzó; las demás quedan programadas o históricas.
- Las referencias de revisión/aprobación se registran tal como se proporcionan y no equivalen a validación
  jurídica, contable, comercial ni de seguros.
- Cotizaciones válidas 30 min (configurable). La aceptación conserva tarifa, reglas, desglose, cargo, zonas y
  condiciones. Cambiar configuración no altera una cotización aún válida ni un contrato aceptado.
- El desglose muestra concepto, cantidad/unidad, tarifa aplicada, cálculo, subtotal, tasa y monto de impuesto,
  y total. Los importes se fijan al emitir la cotización y no se recalculan al cambiar el tarifario. Una
  cotización aceptada no admite cobros posteriores. Las distancias y tiempos son ingresados/verificados por el
  operador; no existe proveedor de navegación conectado.
- No se recalcula automáticamente la espera real ni se añaden cobros a un precio aceptado. Ajustes comerciales
  posteriores están pendientes de definición y validación humana.

## Tiempo, cobertura y capacidad
- Persistir instantes UTC, presentar en `America/El_Salvador`; no depender de la zona horaria del navegador/servidor.
- ETA: +15 min entre 06:00 y 21:00; +5 min de 21:00 a 06:00. Márgenes versionados con la tarifa.
- Estándar/Express conservan ventanas contadas desde la confirmación. Un servicio futuro incompatible debe
  permanecer programado y cotizarse/confirmarse cuando pueda cumplirse; programar no reserva capacidad.
- Distinguir ETA original inmutable, ETA actualizado y ventana contractual inmutable.
- El operador registra distancias y minutos de navegación. No existe proveedor automático conectado.
- Zonas A/B/C mediante polígonos WGS84, horarios y modalidades. Ambas ubicaciones deben estar cubiertas.
  En solapamientos se prefiere el nivel más habitual habilitado (A, luego B, luego C).
- B y C requieren validación manual. Emergencia requiere además aceptación explícita de disponibilidad.
- Confirmar exige repartidor disponible/disponible en ruta, un horario completo, ningún bloqueo, capacidad
  por cantidad/peso/valor, compatibilidad de ruta y ausencia de exclusividad incompatible.
- Intervalos de capacidad `[inicio, fin)`: se permiten reservas adyacentes. Un servicio vencido sin cerrar bloquea nueva asignación.
- La capacidad incluye pedidos confirmados futuros, incidencias y devoluciones. Se libera al entregar, devolver o cancelar.
- No se permite salir de servicio ni modificar capacidad con compromisos activos; tampoco bloquear un intervalo ya comprometido.
- Compatibilidad espacial, seguridad y rentabilidad requieren revisión manual; no se afirman resultados calculados.

## Ciclo y custodia
Solicitud → cotización → pendiente de confirmación → (programado) → confirmado → camino a recolección →
punto de recolección → recolectado → tránsito → punto de entrega → entregado.
Estados alternos: incidencia, devolución, devuelto y cancelado, con grafo validado en `Domain/Rules.cs`.
Después de recolectar no se cancela directamente: se registra devolución. Una incidencia solo puede retomar
el estado previo, cancelar antes de custodia o devolver cuando existe custodia. Estados terminales no reabren.

Editar direcciones, cliente o mercancía solo antes de cotizar. Después se conserva el original: cancelar y crear
una nueva solicitud si cambia el servicio. Reemitir una cotización invalida la anterior para futuras aceptaciones.
Se exige motivo/constancia para cada transición; el expediente contiene el actor autenticado y hora.

Límites provisionales: valor por envío 100, acumulado 150, peso 5 kg, dimensiones 38 × 28 × 26 cm.
Si coinciden pedidos de distintas versiones, rige el menor límite de valor acumulado aceptado.
Se registran contenido, dimensiones, valor, estado exterior y precinto. Las fotografías y PDF se guardan privados
con hash SHA-256, actor y fecha. No se sobreescriben originales. La validación física sigue siendo responsabilidad operativa.

### Constancias de custodia
Recolección, entrega y devolución requieren su constancia antes de cerrar cada etapa. Se verifica un código
numérico de ocho dígitos, válido hasta 24 horas, con máximo cinco intentos persistidos. Reemitir revoca el anterior.
Los códigos solo se guardan mediante un verificador lento con sal y no se devuelven en consultas.
La constancia registra persona, estado exterior, observaciones, evidencia opcional y operador autenticado.
Este control operativo no afirma validez jurídica de una firma electrónica ni verifica automáticamente la identidad civil.

### Vehículos
Cada perfil de repartidor puede tener un vehículo asignado; un vehículo no puede pertenecer a dos perfiles a la vez.
Confirmar exige capacidad física suficiente y mantenimiento vigente para toda la reserva y distancia prevista.
Las lecturas de odómetro no retroceden. Combustible, mantenimiento y gastos generan un único costo financiero
en la misma transacción. Un cambio a fuera de servicio registra incidencia en sus compromisos activos.
No reducir capacidad ni cambiar el vehículo de un repartidor con pedidos comprometidos sin resolverlos primero.

## Documentos y aceptación
Condiciones generales y privacidad tienen versiones inmutables y huella SHA-256. Todas siguen identificadas
como borradores, incluso si se registra una referencia de revisión. No se cargan cláusulas inventadas.
Un expediente se emite sobre un pedido confirmado y conserva su cotización aceptada, remitente/destinatario,
mercancía, ventanas, ETA original y constancias de custodia al momento de emisión. Nueva información requiere
otra versión; no se reescriben originales. La carta de porte es HTML imprimible y escapado, descargado con auditoría.
La aceptación documentada exige evidencia privada del mismo pedido. La integración electrónica exige un token
aleatorio de 256 bits, vencible, revocable y de un uso, ligado al expediente y su huella exacta. Solo se guarda
su hash; el secreto lo genera el consumidor. Ambas vías registran declaraciones, sin certificar identidad o validez
jurídica. La aceptación de un borrador no habilita operación comercial ni modifica el contrato operativo aceptado.

## Finanzas y métricas
Los expedientes de incidencia/reclamación guardan causa, responsable, evidencia del mismo pedido e historial.
Cerrar requiere causa, responsable y resolución. Suspender un servicio conserva su reserva; resolver un expediente
no reanuda automáticamente el pedido. Las compensaciones pagadas requieren administrador y generan un único
reembolso por expediente. Un caso cerrado no admite modificaciones de seguimiento ni nuevas evidencias.

Libro inmutable de ingresos, costos y reembolsos. Ingresos se cuentan al registrar un cobro, nunca al cotizar.
Margen = ingresos − costos − reembolsos. No es contabilidad fiscal ni facturación autorizada.
Las correcciones financieras agregan una reversión única del asiento original, con importe opuesto y fecha actual;
no eliminan el original. La sustitución se registra como un movimiento nuevo. No se revierten reversiones.
Rentabilidad por pedido: todos sus movimientos, aunque ocurran fuera del intervalo de creación del pedido.
USD/hora y USD/km usan mediciones finales declaradas con fuente y criterio de reparto en rutas compartidas.
Sin mediciones se muestran valores ausentes, nunca distancias cotizadas como reales. Las correcciones de medición
son versiones inmutables. El reporte excluye gastos generales sin pedido; no representa beneficio neto contable.
Dashboard: cohorte de solicitudes creadas en el intervalo, entregas de esa cohorte dentro de ventana,
incidencias por evento en el intervalo, solicitudes perdidas marcadas al cancelar, demanda por hora local;
servicios activos/disponibilidad reflejan el estado actual. Consultas por defecto: últimos 30 días.

## Seguimiento y rutas
Detección inicial: detención 3 min, prolongada 7, desvío 200 m sostenido 60 s, aproximación 300 m, pérdida GPS 2 min.
Calidad inicial: precisión máxima 50 m, radio mínimo de inmovilidad 25 m ajustado por incertidumbre,
movimiento desde 1,5 m/s o desplazamiento fuera del radio, continuidad máxima entre muestras 90 s.
Estos parámetros se versionan en tarifas y el detector usa los de la cotización aceptada. Cambiar etapa reinicia
el conteo de inmovilidad; no cuenta espera en recolección/entrega como detención en tránsito. Una brecha de muestras
reinicia los temporizadores. No se infiere tráfico ni causa de una detención. Posición imprecisa no restablece señal.
Eventos tardíos (>2 min), desordenados o repetidos no avanzan el estado vivo. Se guardan los originales;
misma UUID con otro contenido o secuencia reutilizada se rechaza. Un dispositivo activo por repartidor, revocable.
Pérdida de ubicación se comprueba cada 15 s y solo cuando hay dispositivo configurado y servicio en ejecución.
Avisos durables deduplicados con lectura por usuario. Eventos avanzados principalmente en Urgente/Emergencia;
incidentes relevantes para todas las modalidades. Todavía no se entregan a canales externos.
Las rutas son geometrías y estimaciones verificadas por operador: no hay proveedor externo conectado.
Se comprueba posición GPS reciente o declaración manual, capacidad/vehículo/mantenimiento, compromisos,
exclusividad, ventana de la etapa, revisión de seguridad y margen estimado. Un margen negativo exige aceptación
explícita. Una revaloración no altera el precio, ETA original ni ventanas contractuales; actualiza ETA de entrega
solo cuando corresponde a esa etapa. Sin geometría no se afirman desvíos.
