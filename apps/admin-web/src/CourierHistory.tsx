import { useState } from 'react';
import { date, money } from './api';
import { Empty, ErrorBox, Loading, Modal, Table, useData } from './components';
import type { Courier, Order } from './types';
import { modes, statuses } from './types';

export function CourierHistory({ courier, onClose }: { courier: Courier; onClose: () => void }) {
  const [page, setPage] = useState(1);
  const { data, error, loading } = useData<{ total: number; items: Order[] }>(
    `/couriers/${courier.id}/orders?page=${page}`,
  );
  return (
    <Modal title={`Servicios e historial · ${courier.name}`} onClose={onClose}>
      <p className="muted">Servicios asignados conservados como parte del historial operativo.</p>
      <ErrorBox message={error} />
      {loading && !data ? (
        <Loading />
      ) : data?.items.length ? (
        <Table headers={['Pedido', 'Cliente', 'Estado', 'Modalidad', 'Creado', 'Precio aceptado']}>
          {data.items.map((order) => (
            <tr key={order.id}>
              <td>
                <button
                  className="text-button"
                  onClick={() => {
                    onClose();
                    window.dispatchEvent(new CustomEvent('open-order', { detail: order.id }));
                  }}
                >
                  {order.reference}
                </button>
              </td>
              <td>{order.customerName ?? '—'}</td>
              <td>{statuses[order.status]}</td>
              <td>{modes[order.mode]}</td>
              <td>{date(order.createdAt)}</td>
              <td>{order.acceptedTotal === null ? '—' : money(order.acceptedTotal)}</td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>No hay servicios asociados a este repartidor.</Empty>
      )}
      <div className="pagination">
        <span>
          {data?.total ?? 0} servicios · Página {page}
        </span>
        <div>
          <button disabled={page === 1} onClick={() => setPage((x) => x - 1)}>
            Anterior
          </button>
          <button disabled={page * 50 >= (data?.total ?? 0)} onClick={() => setPage((x) => x + 1)}>
            Siguiente
          </button>
        </div>
      </div>
    </Modal>
  );
}
