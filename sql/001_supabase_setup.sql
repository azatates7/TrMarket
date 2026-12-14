-- Run once in the Supabase SQL editor of the MatchForecast project, as the postgres user.
-- Creates a login role that owns only the trmarket schema, so TR Market Events cannot touch MatchForecast tables.

create role trmarket_app with login password 'CHANGE_ME';

-- PostgreSQL 16+ does not let the creator of a role act as it by default. Membership is needed to give the schema
-- to trmarket_app, and lets the Supabase SQL editor and Table Editor (postgres) read and write the trmarket tables.
-- It does not work the other way: trmarket_app gets no access to MatchForecast's tables.
grant trmarket_app to postgres;

create schema if not exists trmarket authorization trmarket_app;

-- Optional check: this should list only the trmarket schema as owned by trmarket_app.
select nspname from pg_namespace where nspowner = 'trmarket_app'::regrole;
