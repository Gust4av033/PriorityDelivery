import { money } from './api';
import {
  formatCalculation,
  formatQuantity,
  formatRate,
  priceLineConcept,
  taxPresentation,
} from './pricing';
import type { PriceResult } from './types';

export function PriceBreakdown({ price }: { price: PriceResult }) {
  const tax = taxPresentation(price);
  return (
    <div className="price-breakdown">
      <div className="table-scroll" tabIndex={0} role="region" aria-label="Desglose de precio">
        <table>
          <thead>
            <tr>
              <th scope="col">Concepto</th>
              <th scope="col">Cantidad y unidad</th>
              <th scope="col">Tarifa aplicada</th>
              <th scope="col">Cálculo</th>
              <th scope="col" className="amount-cell">
                Subtotal (USD)
              </th>
            </tr>
          </thead>
          <tbody>
            {price.lines.map((line) => (
              <tr key={line.code}>
                <td>
                  <strong>{priceLineConcept(line)}</strong>
                </td>
                <td>{formatQuantity(line)}</td>
                <td>{formatRate(line)}</td>
                <td>{formatCalculation(line)}</td>
                <td className="amount-cell">{money(line.amount)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th colSpan={4}>Subtotal</th>
              <td className="amount-cell">{money(price.subtotal)}</td>
            </tr>
            <tr>
              <td colSpan={4}>
                {tax.label}
                <small>{tax.detail}</small>
              </td>
              <td className="amount-cell">{money(price.tax)}</td>
            </tr>
            <tr className="price-total">
              <th colSpan={4}>Total ({price.currency ?? 'USD'})</th>
              <td className="amount-cell">{money(price.total)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
    </div>
  );
}
