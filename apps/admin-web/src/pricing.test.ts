import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { PriceBreakdown } from './PriceBreakdown';
import {
  formatCalculation,
  formatQuantity,
  formatRate,
  priceLineConcept,
  taxPresentation,
} from './pricing';
import type { PriceResult } from './types';

const line = {
  code: 'delivery',
  amount: 0.7,
  concept: 'Km adicionales de entrega (incluye 3 km)',
  quantity: 2,
  unit: 'km',
  rate: 0.35,
  calculation: '(5 km − 3 km incluidos) = 2 km × USD 0.35/km = USD 0.70',
};

describe('presentación del desglose de cotización', () => {
  it('muestra concepto, cantidad, tarifa calculada y subtotal sin recalcular', () => {
    expect(priceLineConcept(line)).toBe('Km adicionales de entrega (incluye 3 km)');
    expect(formatQuantity(line)).toBe('2 km');
    expect(formatRate(line)).toContain('0.35');
    expect(formatRate(line)).toContain('/ km');
    expect(formatCalculation(line)).toContain('USD 0.70');
  });

  it('conserva compatibilidad con líneas históricas sin metadatos', () => {
    const old = { code: 'base', amount: 3.5 };
    expect(priceLineConcept(old)).toBe('Tarifa base');
    expect(formatQuantity(old)).toBe('—');
    expect(formatRate(old)).toBe('—');
    expect(formatCalculation(old)).toContain('Detalle histórico no disponible');
  });

  it('advierte que la tasa 0 no es exención y describe una tasa configurada', () => {
    const zero = taxPresentation({
      lines: [],
      subtotal: 3.5,
      tax: 0,
      total: 3.5,
      taxRate: 0,
    });
    expect(zero.label).toContain('0 %');
    expect(zero.detail).toContain('no significa exención');
    const configured = taxPresentation({
      lines: [],
      subtotal: 3.5,
      tax: 0.46,
      total: 3.96,
      taxRate: 0.13,
    });
    expect(configured.label).toContain('13 %');
    expect(configured.detail).toContain('subtotal');
  });

  it('renderiza columnas, cálculo, impuesto y total', () => {
    const price: PriceResult = {
      currency: 'USD',
      lines: [
        {
          code: 'base',
          amount: 3.5,
          concept: 'Tarifa base · Estándar',
          quantity: 1,
          unit: 'servicio',
          rate: 3.5,
          calculation: '1 servicio × USD 3.50 = USD 3.50',
        },
        line,
      ],
      subtotal: 4.2,
      tax: 0.55,
      total: 4.75,
      taxRate: 0.13,
    };
    const html = renderToStaticMarkup(createElement(PriceBreakdown, { price }));
    expect(html).toContain('Concepto');
    expect(html).toContain('Cantidad y unidad');
    expect(html).toContain('Tarifa aplicada');
    expect(html).toContain('Cálculo');
    expect(html).toContain('Subtotal (USD)');
    expect(html).toContain('Km adicionales de entrega');
    expect(html).toContain('2 km');
    expect(html).toContain('13 %');
    expect(html).toContain('Total (USD)');
    expect(html).toContain('4.75');
  });
});
