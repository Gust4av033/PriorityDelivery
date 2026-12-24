# Priority Delivery · proyecto maestro

Plataforma privada para una operación salvadoreña de mensajería prioritaria.
**No vendemos kilómetros. Vendemos prioridad, disponibilidad y capacidad de respuesta.**

Inicio con una motocicleta y un repartidor, operación principalmente nocturna en San Salvador/AMSS,
recepción 24/7 y cobertura nacional extraordinaria. El propietario conserva su empleo durante la validación.
El modelo admite varios repartidores; no se incorporan subastas ni asignación automática masiva.

## Fase 1
Monorepo, backend central y administración web conectada a persistencia real.
Prioridad: seguridad, configuración comercial, disponibilidad y ciclo del pedido.
Android y portal público quedan reservados para fases posteriores, sin interfaces simuladas.

## Condición de salida comercial
La existencia de una base funcional no autoriza lanzamiento. Deben completarse y verificarse los módulos
operativos pendientes, custodia/evidencias, validación jurídica y de seguros, capacidad física,
seguridad de producción y recuperación ante fallos. No se aceptan pedidos comerciales desde esta fase.

## Fuentes por tema
- Reglas y supuestos operativos: [BUSINESS_RULES](BUSINESS_RULES.md).
- Diseño, ejecución y recuperación: [ARCHITECTURE](ARCHITECTURE.md), [README](../README.md).
- Validaciones externas: [LEGAL_PENDING](LEGAL_PENDING.md).
- Integración: [API_CONTRACTS](API_CONTRACTS.md).
- Evidencias, pendientes y punto de continuación: [IMPLEMENTATION_STATUS](IMPLEMENTATION_STATUS.md).
- Criterios de calidad: [TEST_PLAN](TEST_PLAN.md).
