# Payment backend

Start before playing: double-click start.bat (needs Node 18+).

- Config: .env (copy .env.example). Never commit .env.
- MOCK=1 in .env simulates the gateway locally (no credentials, no real page).
- The game (PaymentGate, GameDirector) asks this server for a payment link, opens it in the browser and waits until the server confirms the payment with the gateway (QUERYTRANSACTION).

