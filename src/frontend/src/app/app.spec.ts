import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth/auth.service';

describe('App', () => {
  const unavailable = signal(false);

  beforeEach(async () => {
    unavailable.set(false);
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), { provide: AuthService, useValue: { unavailable: unavailable.asReadonly() } }],
    }).compileComponents();
  });

  it('renders the router outlet without a banner when the server is up', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('router-outlet')).not.toBeNull();
    expect(element.querySelector('.server-banner')).toBeNull();
  });

  it('shows a banner instead of a blank page when the server is down', () => {
    unavailable.set(true);
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.server-banner')?.textContent).toContain("can't reach its server");
  });
});
