_addon.name = 'EasyFarm'
_addon.author = 'EasyFarm'
_addon.version = '2.0'
_addon.commands = {'easyfarm'}

-- Forwards the chat log, and the results of the player's own spells, to the EasyFarm application so
-- actions can react to them.
-- EasyFarm loads this addon and sends: //easyfarm connect <port> <token>
-- Several EasyFarm windows can be connected at the same time. The addon unloads itself once
-- the last one is gone.
--
-- Datagrams (loopback UDP), addon to application:
--   EF2|<token>|H|               still here; sent on connecting and then regularly
--   EF2|<token>|C|<mode>|<text>  chat line
--   EF2|<token>|S|<index>|<message>  the player's spell was cast: index of the target, and the
--                                number of the game's message about the result
-- Application to addon:
--   EF2|<token>|A                answer to H
--   EF2|<token>|D                disconnect

local socket = require('socket')

local HEARTBEAT_SECONDS = 5
local TIMEOUT_SECONDS = 30
local UNLOAD_SECONDS = 5

local udp = assert(socket.udp())
assert(udp:setsockname('127.0.0.1', 0))
udp:settimeout(0)

-- By token: the port to send to and when the application was last heard from.
local connections = {}
local next_heartbeat = 0
local unload_at = nil

local function send(token, kind, payload)
    udp:sendto('EF2|' .. token .. '|' .. kind .. '|' .. payload, '127.0.0.1', connections[token].port)
end

local function disconnect(token)
    connections[token] = nil
    -- Not at once: the same character may be about to be selected again.
    if not next(connections) then unload_at = os.clock() + UNLOAD_SECONDS end
end

local function receive()
    for _ = 1, 20 do
        local data = udp:receive()
        if not data then return end

        local token, kind = data:match('^EF2|(%w+)|(%u)$')
        if token and connections[token] then
            if kind == 'A' then
                connections[token].heard_at = os.clock()
            elseif kind == 'D' then
                disconnect(token)
            end
        end
    end
end

windower.register_event('addon command', function(command, port, token)
    port = tonumber(port)
    if command and command:lower() == 'connect' and port and token and token:match('^%w+$') then
        connections[token] = {port = port, heard_at = os.clock()}
        unload_at = nil
        send(token, 'H', '')
    end
end)

windower.register_event('incoming text', function(original, _, mode)
    if original and original ~= '' then
        for token in pairs(connections) do
            send(token, 'C', tostring(mode or 0) .. '|' .. original:sub(1, 1000))
        end
    end
end)

-- Not from the chat log: its wording depends on the language and on addons like battlemod.
windower.register_event('action', function(act)
    if act.category ~= 4 or not next(connections) then return end

    local player = windower.ffxi.get_player()
    if not player or act.actor_id ~= player.id then return end

    local target = act.targets and act.targets[1]
    local result = target and target.actions and target.actions[1]
    local mob = result and windower.ffxi.get_mob_by_id(target.id)
    if not mob or not mob.index then return end

    for token in pairs(connections) do
        send(token, 'S', mob.index .. '|' .. (result.message or 0))
    end
end)

windower.register_event('prerender', function()
    local now = os.clock()
    if unload_at and now >= unload_at then
        unload_at = nil
        windower.send_command('lua unload EasyFarm')
        return
    end

    if not next(connections) then return end
    receive()

    if now < next_heartbeat then return end
    next_heartbeat = now + HEARTBEAT_SECONDS

    for token, connection in pairs(connections) do
        if now - connection.heard_at > TIMEOUT_SECONDS then
            disconnect(token)
        else
            send(token, 'H', '')
        end
    end
end)
