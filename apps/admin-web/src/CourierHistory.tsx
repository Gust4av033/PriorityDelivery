import { useState } from 'react';
import { date, money } from './api';
import { Badge, Empty, ErrorBox, Loading, Modal, ModeBadge, Table, useData } from './components';
import { courierStatuses, type Courier, type Order } from './types';

export function CourierHistory({ courier, onClose }: { courier: Courier; onClose: () => void }) {
  const [page, setPage] = useState(1);
  const { data, error, loading } = useData<{ total: number; items: Order[] }>(
    `/couriers/${courier.id}/orders?page=${page}`,
  );
  return (
    <Modal title={`Servicios e historial · ${courier.name}`} onClose={onClose}>
      <div className="courier-summary">
        <span className={`badge courier-${courier.status}`}>{courierStatuses[courier.status]}</span>
        <small>{courier.capacityKg} kg · Hasta {courier.maxConcurrentOrders} pedidos simultáneos</small>
      </div>
      <ErrorBox message={error} />
      {loading && !data ? (
        <Loading />
      ) : data?.items.length ? (
        <Table label="Servicios asignados" headers={['Pedido', 'Cliente', 'Estado', 'Modalidad', 'Creado', 'Precio aceptado']}>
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
              <td><Badge status={order.status} /></td>
              <td><ModeBadge mode={order.mode} /></td>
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
