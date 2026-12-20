# BTCUSD cTrader Bot

This repository contains the `BtcTrendBot` cTrader cBot.

## Build

The cTrader Algo build runs through GitHub Actions on pushes to `main` that change the bot source, project, or build workflow. It can also be started manually from the Actions tab.

## Install

After a successful build, download the `BTCUSD-BtcTrendBot-algo` artifact from the GitHub Actions run and import the `.algo` file into cTrader.

## Suggested initial testing

- Attach to the BTCUSD H1 chart, as intended by the strategy source.
- Start on a demo account.
- Keep risk per trade at or below the default 0.5% while validating behavior.
- Confirm the symbol's minimum volume, tick value, spread, and stop-distance rules with the broker before live use.

The bot does not guarantee profits. Continuous scanning does not mean it will trade when filters are not satisfied.
