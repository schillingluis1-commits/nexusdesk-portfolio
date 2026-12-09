import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth/auth.guards';

// Feature pages are lazy-loaded: each becomes its own chunk, keeping the initial bundle small.
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Sign in · NexusDesk',
    loadComponent: () => import('./features/auth/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    title: 'Create organization · NexusDesk',
    loadComponent: () => import('./features/auth/register.page').then((m) => m.RegisterPage),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell.component').then((m) => m.ShellComponent),
    children: [
      {
        path: '',
        title: 'Dashboard · NexusDesk',
        loadComponent: () => import('./features/dashboard/dashboard.page').then((m) => m.DashboardPage),
      },
      {
        path: 'customers',
        title: 'Customers · NexusDesk',
        loadComponent: () => import('./features/customers/customer-list.page').then((m) => m.CustomerListPage),
      },
      {
        path: 'customers/new',
        title: 'New customer · NexusDesk',
        loadComponent: () => import('./features/customers/customer-form.page').then((m) => m.CustomerFormPage),
      },
      {
        path: 'customers/:id',
        title: 'Customer · NexusDesk',
        loadComponent: () => import('./features/customers/customer-detail.page').then((m) => m.CustomerDetailPage),
      },
      {
        path: 'customers/:id/edit',
        title: 'Edit customer · NexusDesk',
        loadComponent: () => import('./features/customers/customer-form.page').then((m) => m.CustomerFormPage),
      },
      {
        path: 'products',
        title: 'Products · NexusDesk',
        loadComponent: () => import('./features/products/product-list.page').then((m) => m.ProductListPage),
      },
      {
        path: 'products/new',
        title: 'New product · NexusDesk',
        loadComponent: () => import('./features/products/product-form.page').then((m) => m.ProductFormPage),
      },
      {
        path: 'products/:id',
        title: 'Product · NexusDesk',
        loadComponent: () => import('./features/products/product-form.page').then((m) => m.ProductFormPage),
      },
      {
        path: 'invoices',
        title: 'Invoices · NexusDesk',
        loadComponent: () => import('./features/invoices/invoice-list.page').then((m) => m.InvoiceListPage),
      },
      {
        path: 'invoices/new',
        title: 'New invoice · NexusDesk',
        loadComponent: () => import('./features/invoices/invoice-new.page').then((m) => m.InvoiceNewPage),
      },
      {
        path: 'invoices/:id',
        title: 'Invoice · NexusDesk',
        loadComponent: () => import('./features/invoices/invoice.page').then((m) => m.InvoicePage),
      },
      {
        path: 'settings/company',
        title: 'Company details · NexusDesk',
        loadComponent: () => import('./features/settings/company.page').then((m) => m.CompanyPage),
      },
      {
        path: 'settings/activity',
        title: 'Activity log · NexusDesk',
        loadComponent: () => import('./features/settings/activity.page').then((m) => m.ActivityPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
