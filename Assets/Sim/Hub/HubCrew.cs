namespace Mothership.Sim
{
    /// <summary>
    /// The civilians are the crew pool: a built ship takes its crew from them. Docked civilians go first; when too few
    /// are docked, civilians outside are marked and leave the population when they next land (a shuttle stops its job
    /// and flies home). A retired civilian keeps its slot but never launches again.
    /// </summary>
    public sealed partial class Hub
    {
        private int _retired;
        private int _owedOnLanding;

        /// <summary>Civilians not yet taken as crew: the population.</summary>
        public int Population => Count - _retired - _owedOnLanding - _lost;

        /// <summary>Civilians taken as crew so far, including those still flying home.</summary>
        public int CrewTaken => _retired + _owedOnLanding;

        /// <summary>Whether a newcomer can join: civilian slots in use (population and crew flying home) are below the cap.</summary>
        public bool CanAddCivilians => Count - _retired - _lost < Capacity;

        /// <summary>Whether a civilian is marked as crew and will retire when it lands.</summary>
        public bool IsCrewOnLanding(int ship) => _crewOnLanding[ship];

        /// <summary>Takes crew from the population. Returns false and changes nothing when too few are free.</summary>
        public bool TakeCrew(int count)
        {
            if (count < 0)
            {
                throw new System.ArgumentException("Crew must not be negative.", nameof(count));
            }

            if (count > Population)
            {
                return false;
            }

            var left = TakeDocked(count, CivilianRole.Jobless);
            left = TakeDocked(left, CivilianRole.Shuttle);
            for (var ship = 0; ship < Count && left > 0; ship++)
            {
                if (_state[ship] == CivilianState.Retired || _state[ship] == CivilianState.Lost || _crewOnLanding[ship])
                {
                    continue;
                }

                _crewOnLanding[ship] = true;
                _owedOnLanding++;
                left--;
                if (_role[ship] != CivilianRole.Jobless && _state[ship] != CivilianState.Stranded)
                {
                    Demote(ship); // no new job leg: home and land (a stranded ship goes home after its rescue)
                    _needsRebalance = true;
                }
            }

            return true;
        }

        /// <summary>Crew that comes back (a cancelled build, a removed factory) rejoins the population: civilians still
        /// flying home as crew stay civilians, the rest dock inside again. Returns how many came back; never past the
        /// civilian cap.</summary>
        public int ReturnCrew(int count)
        {
            if (count < 0)
            {
                throw new System.ArgumentException("Crew must not be negative.", nameof(count));
            }

            var back = 0;
            for (var ship = 0; ship < Count && back < count && _owedOnLanding > 0; ship++)
            {
                if (_crewOnLanding[ship])
                {
                    _crewOnLanding[ship] = false;
                    _owedOnLanding--;
                    back++;
                }
            }

            while (back < count && CanAddCivilians)
            {
                var ship = NewCivilian();
                _state[ship] = CivilianState.Docked;
                _timer[ship] = _random.Range(0f, _config.RestMaxSeconds);
                back++;
            }

            _needsRebalance |= back > 0;
            return back;
        }

        private int TakeDocked(int count, CivilianRole role)
        {
            for (var ship = 0; ship < Count && count > 0; ship++)
            {
                if (_state[ship] == CivilianState.Docked && _role[ship] == role && !_crewOnLanding[ship])
                {
                    Retire(ship);
                    count--;
                }
            }

            return count;
        }

        private int TakeRetiredSlot()
        {
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == CivilianState.Retired)
                {
                    _retired--;
                    return ship;
                }
            }

            throw new System.InvalidOperationException("The retired count says a slot is free, but none is.");
        }

        private void Retire(int ship)
        {
            if (_crewOnLanding[ship])
            {
                _crewOnLanding[ship] = false;
                _owedOnLanding--;
            }

            if (_role[ship] != CivilianRole.Jobless)
            {
                _needsRebalance = true; // a job opens for someone else
            }

            _role[ship] = CivilianRole.Jobless;
            _registry.Cancel(ship);
            _state[ship] = CivilianState.Retired;
            _targetKind[ship] = TargetNone;
            _retired++;
        }
    }
}
