import { money } from './api';
import type { PriceLine, PriceResult } from './types';

export const legacyLineLabels: Record<string, string> = {
  base: 'Tarifa base',
  delivery: 'Km adicionales de entrega',
  pickup: 'Km adicionales hasta recolección',
  wait: 'Espera adicional',
  package: 'Recargo por tamaño',
  return: 'Retorno interdepartamental',
  holiday: 'Recargo por día festivo',
  night: 'Recargo nocturno',
};

const numberFormat = new Intl.NumberFormat('es-SV', {
  maximumFractionDigits: 4,
});

export function priceLineConcept(line: PriceLine) {
  return line.concept?.trim() || legacyLineLabels[line.code] || line.code;
}

export function formatQuantity(line: PriceLine) {
  if (line.quantity == null) return '—';
  const quantity = numberFormat.format(line.quantity);
  return line.unit ? `${quantity} ${line.unit}` : quantity;
}

export function formatRate(line: PriceLine) {
  if (line.rate == null) return '—';
  return line.unit ? `${money(line.rate)} / ${line.unit}` : money(line.rate);
}

export function formatCalculation(line: PriceLine) {
  if (line.calculation?.trim()) return line.calculation.trim();
  if (line.quantity == null || line.rate == null)
    return 'Detalle histórico no disponible; se conserva el importe cotizado.';
  const unit = line.unit ? ` ${line.unit}` : '';
  return `${numberFormat.format(line.quantity)}${unit} × ${money(line.rate)}`;
}

export function taxPresentation(price: PriceResult) {
  if (price.taxRate == null)
    return {
      label: 'Impuesto registrado',
      detail: 'Cotización histórica sin tasa impositiva explícita en el desglose.',
    };
  if (price.taxRate === 0)
    return {
      label: 'Impuesto · tasa configurada 0 %',
      detail:
        'La tasa 0 % está configurada sin validación tributaria; no significa exención ni cumplimiento fiscal.',
    };
  const percent = numberFormat.format(price.taxRate * 100);
  return {
    label: `Impuesto · ${percent} %`,
    detail: `${percent} % aplicado sobre el subtotal de ${money(price.subtotal)}.`,
  };
}
