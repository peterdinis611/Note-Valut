import {
  columnFilteringFeature,
  constructTable,
  createFilteredRowModel,
  createPaginatedRowModel,
  createSortedRowModel,
  filterFns,
  globalFilteringFeature,
  rowPaginationFeature,
  rowSortingFeature,
  sortFns,
  tableFeatures
} from "@tanstack/table-core";
import { storeReactivityBindings } from "@tanstack/table-core/store-reactivity-bindings";

const features = tableFeatures({
  coreReactivityFeature: storeReactivityBindings(),
  rowSortingFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns,
  globalFilteringFeature,
  columnFilteringFeature,
  filteredRowModel: createFilteredRowModel(),
  filterFns,
  rowPaginationFeature,
  paginatedRowModel: createPaginatedRowModel()
});

function haystack(row) {
  return Object.values(row.values ?? {}).join(" ");
}

function order(request) {
  const columns = (request.columns ?? []).map((name) => ({
    id: name,
    accessorFn: (row) => row.values?.[name] ?? "",
    header: name
  }));

  const table = constructTable({
    features,
    columns: [
      {
        id: "search",
        accessorFn: haystack,
        header: "search"
      },
      ...columns
    ],
    data: request.rows ?? [],
    globalFilterFn: "includesString",
    getRowId: (row) => row.id
  });

  table.setGlobalFilter((request.filter ?? "").trim());
  table.setSorting(request.sort ? [{ id: request.sort, desc: !!request.desc }] : []);
  const pageSize = Math.max(1, request.pageSize ?? 12);
  table.setPageSize(pageSize);
  const pageCount = Math.max(1, table.getPageCount());
  const page = Math.min(Math.max(0, request.page ?? 0), pageCount - 1);
  table.setPageIndex(page);

  return {
    ids: table.getRowModel().rows.map((row) => row.id),
    page,
    pageCount,
    total: table.getFilteredRowModel().rows.length
  };
}

window.noteValutAdminTable = { order };
